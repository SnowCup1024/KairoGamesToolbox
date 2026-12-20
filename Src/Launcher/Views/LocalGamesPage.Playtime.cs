using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KairosoftGameToolbox.Views;

public sealed partial class LocalGamesPage
{
    private async void Merge_Click(object sender, RoutedEventArgs args) => await RunAsync(MergeAsync);

    private async Task MergeAsync()
    {
        var order = library.LocalOrder();
        var copies = roots.SelectMany(root => root.Games)
            .Where(g => library.Copies(g.AppId).Contains(g) && !library.IsSteamDirectory(g.AppId, g.Directory))
            .OrderBy(g => order.GetValueOrDefault(g.AppId, int.MaxValue))
            .ThenBy(g => g.Directory, StringComparer.OrdinalIgnoreCase).ToArray();
        if (copies.Length == 0)
        {
            window.Model.Notify("没有可合并计时的本地副本。", InfoBarSeverity.Informational);
            return;
        }
        var panel = new StackPanel { Spacing = 12 };
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var list = new StackPanel { Spacing = 8, Padding = new Thickness(0, 0, 10, 0) };
        panel.Children.Add(hint);
        panel.Children.Add(new ScrollViewer
        {
            MaxHeight = Math.Clamp(window.Content.ActualSize.Y * .48, 160, 440),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = list
        });
        var dialog = Dialog("合并计时", panel, "确认合并");
        dialog.Resources["ContentDialogMaxWidth"] = Math.Min(680d, window.Content.ActualSize.X - 48);
        var boxes = new Dictionary<LocalInstall, (CheckBox Box, Border Card)>();
        var selected = new HashSet<LocalInstall>();
        var historical = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var history = new StackPanel { Spacing = 6, Visibility = Visibility.Collapsed };
        var showHistory = new Button { Content = "合并历史数据", HorizontalAlignment = HorizontalAlignment.Left };
        var rows = new StackPanel { Spacing = 6 };
        history.Children.Add(showHistory);
        history.Children.Add(rows);
        uint? target = null;
        var revision = 0;
        string Key(LocalInstall item) => library.Groups.Key(item.AppId, item.Directory);
        string[] Active(uint id) => copies.Where(c => c.AppId == id).Select(c => c.Directory).ToArray();
        void Update()
        {
            var first = selected.FirstOrDefault();
            foreach (var (copy, (box, card)) in boxes)
            {
                card.Visibility = first == null || first.AppId == copy.AppId ? Visibility.Visible : Visibility.Collapsed;
                box.IsChecked = selected.Contains(copy);
            }
            if (target != first?.AppId)
            {
                revision++;
                target = first?.AppId;
                historical.Clear();
                rows.Children.Clear();
                history.Visibility = target == null ? Visibility.Collapsed : Visibility.Visible;
                showHistory.Visibility = Visibility.Visible;
            }
            var count = selected.Select(Key).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            dialog.IsPrimaryButtonEnabled = count > 1 || historical.Count > 0;
            dialog.SecondaryButtonText = first != null && count == 1 && historical.Count == 0 &&
                library.Groups.CanSplit(first.AppId, Key(first), Active(first.AppId)) ? "取消路径合并" : "";
            hint.Text = first == null ? "选择一个本地副本，再勾选同一游戏的其他副本。"
                : $"已选 {selected.Count} 个副本。合并后共用一条时间明细，启动和游戏文件互不影响。";
        }
        foreach (var copy in copies)
        {
            var box = new CheckBox
            {
                Content = Row(copy, compact: true), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 0, 14, 0)
            };
            box.Click += (_, _) =>
            {
                var group = copies.Where(c => c.AppId == copy.AppId &&
                    string.Equals(Key(c), Key(copy), StringComparison.OrdinalIgnoreCase));
                if (box.IsChecked == true) selected.UnionWith(group);
                else selected.ExceptWith(group);
                Update();
            };
            var card = DialogDesign.Choice(box, dialog.RequestedTheme);
            boxes.Add(copy, (box, card));
            list.Children.Add(card);
        }
        list.Children.Add(history);
        showHistory.Click += async (_, _) =>
        {
            if (target is not uint id) return;
            var request = revision;
            showHistory.Visibility = Visibility.Collapsed;
            rows.Children.Add(new TextBlock { Text = "正在检查历史目录…", Opacity = .7 });
            try
            {
                var active = library.Copies(id).Select(Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var groups = library.Clock.Sources(id)
                    .GroupBy(r => library.Groups.Key(id, r.Directory!), StringComparer.OrdinalIgnoreCase)
                    .Where(g => !active.Contains(g.Key)).ToArray();
                var games = catalog;
                var missing = await Task.Run(() => groups.Where(g => g.All(r =>
                    Obsolete(new(id, r.Directory!), games))).OrderByDescending(g => g.Max(r => r.Last)).ToArray());
                if (request != revision || !rows.IsLoaded || lifetime.IsCancellationRequested) return;
                rows.Children.Clear();
                rows.Children.Add(new TextBlock { Text = missing.Length == 0 ? "没有可合并的失效目录记录。" :
                    "勾选要计入当前副本的历史记录。原始数据会保留。", TextWrapping = TextWrapping.Wrap, Opacity = .75 });
                foreach (var group in missing)
                {
                    var text = new StackPanel { Spacing = 4 };
                    text.Children.Add(new TextBlock { Text = string.Join("\n", group.Select(r => r.Directory)),
                        TextWrapping = TextWrapping.Wrap });
                    var duration = LibraryTile.Duration(group.Sum(r => r.Seconds ?? 0));
                    var last = group.Max(r => r.Last)?.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    text.Children.Add(new TextBlock { Text = $"{duration}    最近运行 {last}", FontSize = 12, Opacity = .7 });
                    var box = new CheckBox { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch };
                    box.Click += (_, _) =>
                    {
                        if (box.IsChecked == true) historical.Add(group.Key);
                        else historical.Remove(group.Key);
                        Update();
                    };
                    rows.Children.Add(DialogDesign.Choice(box, dialog.RequestedTheme));
                }
            }
            catch (Exception ex)
            {
                if (request != revision) return;
                Core.BetaLog.Write("检查历史计时目录失败", ex);
                rows.Children.Clear();
                rows.Children.Add(new TextBlock { Text = "暂时无法读取历史记录。" });
            }
        };
        Update();
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.None || selected.Count == 0) return;
        lifetime.Token.ThrowIfCancellationRequested();
        var id = selected.First().AppId;
        var split = result == ContentDialogResult.Secondary;
        if (split && await Dialog("取消路径合并？", "各副本将分别显示游戏时间，已经关联的历史数据仍与原目标一起统计。", "确认取消合并")
            .ShowAsync() != ContentDialogResult.Primary) return;
        library.ChangeGroup(id, selected.Select(c => c.Directory).ToArray(), historical, Active(id), split);
        window.Model.Notify(split ? "已取消路径合并。" : "已合并本地游戏时间。", InfoBarSeverity.Success);
    }

    private static bool Obsolete(LocalInstall copy, Game[] games)
    {
        try
        {
            // 解除关联或屏蔽不代表原文件已失效。只检查有计时记录的旧路径。
            _ = File.GetAttributes(Path.Combine(copy.Directory, "KairoGames.exe"));
            _ = File.GetAttributes(Path.Combine(copy.Directory, "KairoGames_Data", "app.info"));
            LocalGames.LaunchFile(copy, games);
            return false;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or InvalidDataException)
        {
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { return false; }
    }
}
