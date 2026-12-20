using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace KairosoftGameToolbox.Views;

public sealed partial class LocalGamesPage : UserControl
{
    private readonly MainWindow window;
    private readonly LibraryViewModel library;
    private readonly CoverService covers;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<string, LocalScan> scans = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> collapsed = new(StringComparer.OrdinalIgnoreCase);
    private LocalRoot[] roots = [];
    private Game[] catalog = [];
    private bool busy;
    private bool recheck;
    private bool ready;
    private LocalShortcut? pendingShortcut = LocalShortcut.Requested;

    internal async void LaunchShortcut(LocalShortcut shortcut)
    {
        if (!ready) { pendingShortcut = shortcut; return; }
        var copy = library.Copies(shortcut.Id).FirstOrDefault(c => LocalShortcut.For(c) == shortcut);
        void Warn(string text) => window.Model.Notify(text, InfoBarSeverity.Warning);
        if (copy == null || library.IsSteamDirectory(copy.AppId, copy.Directory))
        {
            Warn("快捷方式对应的本地副本已不可用，请检查游戏关联。");
            return;
        }
        await new GameActions(library, Warn).ExecuteAsync(copy.AppId,
            new Source("本地游戏", copy.Directory, Operation.Play, true), () => !lifetime.IsCancellationRequested);
    }

    private void CreateShortcut(LocalInstall copy)
    {
        try
        {
            var title = catalog.First(g => g.Appid == copy.AppId).Title;
            var alias = library.CopyName(copy.AppId, copy.Directory);
            LocalShortcut.Create(copy, alias ?? title);
            window.Model.Notify("已创建桌面快捷方式。", InfoBarSeverity.Success);
        }
        catch (Exception error)
        {
            KairosoftGameToolbox.Core.BetaLog.Write("创建桌面快捷方式失败", error);
            window.Model.Notify("无法创建快捷方式，请检查桌面写入权限。", InfoBarSeverity.Error);
        }
    }

    public LocalGamesPage(MainWindow window, LibraryViewModel library, CoverService covers)
    {
        this.window = window;
        this.library = library;
        this.covers = covers;
        InitializeComponent();
        Motion.Feedback(Add);
        Motion.Feedback(Merge);
        Motion.Feedback(Rescan);
        window.Closed += (_, _) => lifetime.Cancel();
        library.CatalogLoaded += async games =>
        {
            if (ReferenceEquals(catalog, games)) return;
            var changed = ready && (catalog.Length != games.Length ||
                catalog.Zip(games).Any(pair => pair.First.Appid != pair.Second.Appid ||
                    !pair.First.Names.SequenceEqual(pair.Second.Names) ||
                    !(pair.First.SteamNames ?? []).SequenceEqual(pair.Second.SteamNames ?? [])));
            catalog = games;
            if (ready) Render();
            if (!changed || roots.Length == 0) return;
            if (busy) recheck = true;
            else await RunAsync(() => ScanAsync(roots));
        };
        library.CopyRenamed += Render;
        library.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(library.Sort)) RefreshOrder();
        };
        library.Steam.Updated += () =>
        {
            if (library.Sort == -1) RefreshOrder();
        };
        library.ScanLocal += async () => await RunAsync(async () =>
        {
            if (!ready)
            {
                roots = LocalGames.Load();
                ready = true;
                library.SetLocalGames(roots.Where(root => !LocalGames.IsRoot(root.Path)).SelectMany(root => root.Games));
            }
            if (pendingShortcut is { } shortcut)
            {
                pendingShortcut = null;
                LaunchShortcut(shortcut);
            }
            if (roots.Length > 0) await ScanAsync(roots);
        });
        UpdateControls();
    }

    private void UpdateControls()
    {
        Manual.IsEnabled = Add.IsEnabled = !busy && ready;
        Merge.IsEnabled = !busy && roots.Any(r => r.Games.Length > 0);
        Rescan.IsEnabled = !busy && roots.Length > 0;
        FolderScroll.IsEnabled = !busy;
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Progress.IsIndeterminate = busy;
        Empty.Visibility = roots.Length == 0 && !busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (busy || lifetime.IsCancellationRequested) return;
        busy = true;
        UpdateControls();
        try { await operation(); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (lifetime.IsCancellationRequested) return;
            Core.BetaLog.Write("本地游戏目录操作失败", error);
            if (!ready)
            {
                EmptyTitle.Text = "无法读取游戏目录";
                EmptyHint.Text = "请检查 Settings 下的 local-games.json，原文件已保留。";
            }
            window.Model.Notify("本地游戏目录操作失败，请检查路径或访问权限。", InfoBarSeverity.Error);
        }
        finally
        {
            busy = false;
            if (!lifetime.IsCancellationRequested)
            {
                UpdateControls();
                if (recheck)
                {
                    recheck = false;
                    if (roots.Length > 0) await RunAsync(() => ScanAsync(roots));
                }
            }
        }
    }

    private async void Manual_Click(object sender, RoutedEventArgs args) => await RunAsync(async () =>
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".exe");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        var file = await picker.PickSingleFileAsync();
        if (file == null || lifetime.IsCancellationRequested) return;
        var folder = LocalGames.Normalize(Path.GetDirectoryName(file.Path)!);
        var root = roots.FirstOrDefault(r => LocalGames.Includes(r.Path, folder));
        if (LocalGames.IsRoot(folder) || (root == null && roots.Any(r => LocalGames.Overlap(r.Path, folder))))
        {
            window.Model.Notify("请选择具体游戏文件夹内的主程序，不能包含已有目录。", InfoBarSeverity.Warning);
            return;
        }

        var options = catalog.OrderBy(g => g.Title).ToArray();
        var choice = new ComboBox { ItemsSource = options, DisplayMemberPath = nameof(Game.Title),
            HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "选择对应游戏" };
        try
        {
            var match = LocalGames.Inspect(file.Path, catalog);
            choice.SelectedItem = options.First(g => g.Appid == match.AppId);
        }
        catch (InvalidDataException) { /* 未识别的标题可由用户指定。 */ }
        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(new TextBlock { Text = file.Path, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(choice);
        var dialog = Dialog("手动关联游戏", body, "确认关联");
        dialog.IsPrimaryButtonEnabled = choice.SelectedItem != null;
        choice.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = choice.SelectedItem != null;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || choice.SelectedItem is not Game game) return;
        LocalInstall copy;
        try { copy = LocalGames.Inspect(file.Path, catalog, new(game.Appid, folder)); }
        catch (InvalidDataException error)
        {
            window.Model.Notify(error.Message, InfoBarSeverity.Warning);
            return;
        }
        bool Other(LocalInstall c) => !c.Directory.Equals(folder, StringComparison.OrdinalIgnoreCase);
        var current = root ?? new LocalRoot(folder, []);
        var next = current with
        {
            Games = [.. current.Games.Where(Other), copy],
            Blocked = current.Blocked.Where(Other).ToArray()
        };
        var updated = root == null ? roots.Append(next).ToArray() : roots.Select(r => r == root ? next : r).ToArray();
        LocalGames.Save(updated);
        roots = updated;
        var scan = new LocalScan(next);
        if (scans.TryGetValue(next.Path, out var prior))
        {
            scan.Found.AddRange(prior.Found.Where(Other));
            scan.Issues.AddRange(prior.Issues.Where(i => !i.Directory.Equals(folder, StringComparison.OrdinalIgnoreCase)));
        }
        scan.Found.Add(copy);
        scans[next.Path] = scan;
        Render();
    });

    private async void Add_Click(object sender, RoutedEventArgs args) => await RunAsync(() => PickAsync(null));
    private async void Rescan_Click(object sender, RoutedEventArgs args) => await RunAsync(() => ScanAsync(roots));

    private ContentDialog Dialog(string title, object content, string action)
    {
        var glyph = title switch
        {
            "合并计时" or "取消路径合并？" => "\uE823",
            "管理屏蔽" => "\uE711",
            "解除游戏关联？" or "移除游戏目录？" => "\uE74D",
            _ => "\uE8B7"
        };
        return DialogDesign.Create((FrameworkElement)window.Content, title, glyph, content, action);
    }

    private async Task PickAsync(LocalRoot? previous)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        var folder = await picker.PickSingleFolderAsync();
        if (folder == null || lifetime.IsCancellationRequested) return;
        var path = LocalGames.Normalize(folder.Path);
        if (LocalGames.IsRoot(path))
        {
            window.Model.Notify("不能添加磁盘或共享根目录，请选择具体的游戏文件夹。", InfoBarSeverity.Warning);
            return;
        }
        if (roots.Any(r => r != previous && !LocalGames.IsRoot(r.Path) && LocalGames.Overlap(r.Path, path)))
        {
            window.Model.Notify("目录已添加，或与已有目录存在包含关系。", InfoBarSeverity.Warning);
            return;
        }
        if (previous != null)
        {
            if (path.Equals(previous.Path, StringComparison.OrdinalIgnoreCase)) { await ScanAsync([previous]); return; }
            var confirm = Dialog("更改游戏目录？", $"原目录的关联和屏蔽记录将移除，游戏文件会保留。\n\n{previous.Path}\n→ {path}", "更改目录");
            if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        }
        await ScanAsync([new LocalRoot(path, [])], previous);
    }

    private async Task RemoveAsync(LocalRoot root)
    {
        var confirm = Dialog("移除游戏目录？", $"移除此目录下的游戏关联和屏蔽记录，保留游戏文件。\n\n{root.Path}", "移除目录");
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        var next = roots.Where(r => r != root).ToArray();
        LocalGames.Save(next);
        roots = next;
        scans.Remove(root.Path);
        Render();
    }

    private async Task UnlinkAsync(LocalRoot root, LocalInstall item)
    {
        var confirm = Dialog("解除游戏关联？", $"解除后，重新扫描时仍会发现此副本。选择屏蔽后将不再提示添加。游戏文件和其他副本不受影响。\n\n{item.Directory}", "解除关联");
        confirm.SecondaryButtonText = "解除并屏蔽";
        var result = await confirm.ShowAsync();
        if (result == ContentDialogResult.None) return;
        ReplaceRoot(root, root with
        {
            Games = root.Games.Where(g => g != item).ToArray(),
            Blocked = result == ContentDialogResult.Secondary ? [.. root.Blocked, item] : root.Blocked
        });
    }

    private async Task ManageBlockedAsync(LocalRoot root)
    {
        if (root.Blocked.Length == 0)
        {
            await Dialog("管理屏蔽", "此目录暂无屏蔽的游戏。", "").ShowAsync();
            return;
        }
        var removed = await ChooseAsync(root.Blocked, managing: true);
        if (removed.Count != 0)
            ReplaceRoot(root, root with { Blocked = root.Blocked.Where(g => !removed.Contains(g)).ToArray() });
    }

    private void ReplaceRoot(LocalRoot root, LocalRoot replacement)
    {
        var next = roots.Select(r => r == root ? replacement : r).ToArray();
        LocalGames.Save(next);
        roots = next;
        Render();
    }

    private async Task ScanAsync(LocalRoot[] targets, LocalRoot? previous = null)
    {
        var games = catalog;
        var token = lifetime.Token;
        var results = await Task.Run(() => targets.Select(r => LocalGames.Scan(r, games, token)).ToArray(), token);
        token.ThrowIfCancellationRequested();
        if (recheck && !ReferenceEquals(games, catalog))
        {
            if (ReferenceEquals(targets, roots)) recheck = false;
            await ScanAsync(targets, previous);
            return;
        }
        if (previous != null && results[0].Warning != null)
        {
            window.Model.Notify("新目录不可用，已保留原目录。", InfoBarSeverity.Warning);
            return;
        }
        var candidates = results.SelectMany(scan => scan.Found.Where(g => !scan.Confirmed(g) && !scan.Root.IsBlocked(g))).ToArray();
        var selected = candidates.Length == 0 ? new HashSet<LocalInstall>() : await ChooseAsync(candidates);
        token.ThrowIfCancellationRequested();
        var next = roots.ToList();
        if (previous != null) next.Remove(previous);
        foreach (var scan in results)
        {
            var root = scan.Commit(selected);
            var index = next.IndexOf(scan.Root);
            if (index < 0) next.Add(root);
            else next[index] = root;
        }
        var changed = next.Count != roots.Length || next.Where((r, i) =>
            r.Path != roots[i].Path || !r.Games.SequenceEqual(roots[i].Games)).Any();
        if (changed) LocalGames.Save(next.ToArray());
        roots = next.ToArray();
        if (previous != null) scans.Remove(previous.Path);
        foreach (var scan in results) scans[scan.Root.Path] = scan;
        Render();
    }

    private async Task<HashSet<LocalInstall>> ChooseAsync(LocalInstall[] candidates, bool managing = false)
    {
        var list = new StackPanel { Spacing = 8, Padding = new Thickness(0, 0, 10, 0) };
        var dialog = Dialog(managing ? "管理屏蔽" : "发现新的本地游戏", new ScrollViewer
        {
            MaxHeight = Math.Clamp(window.Content.ActualSize.Y * .55, 200, 480),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = list
        }, managing ? "移除屏蔽" : "添加所选");
        dialog.CloseButtonText = managing ? "取消" : "暂不添加";
        dialog.IsPrimaryButtonEnabled = false;
        dialog.Resources["ContentDialogMaxWidth"] = Math.Min(680d, window.Content.ActualSize.X - 48);
        var all = new CheckBox { Content = $"全选    0 / {candidates.Length}" };
        list.Children.Add(all);
        var boxes = new List<CheckBox>();
        HashSet<LocalInstall> selected = [];
        foreach (var game in candidates)
        {
            var box = new CheckBox
            {
                Content = Row(game, compact: true), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 0, 14, 0)
            };
            box.Click += (_, _) =>
            {
                if (box.IsChecked == true) selected.Add(game);
                else selected.Remove(game);
                all.IsChecked = selected.Count == 0 ? false : selected.Count == candidates.Length ? true : null;
                all.Content = $"全选    {selected.Count} / {candidates.Length}";
                dialog.IsPrimaryButtonEnabled = selected.Count > 0;
            };
            boxes.Add(box);
            list.Children.Add(DialogDesign.Choice(box, dialog.RequestedTheme));
        }
        all.Click += (_, _) =>
        {
            all.IsChecked = selected.Count != candidates.Length;
            foreach (var box in boxes) box.IsChecked = all.IsChecked;
            selected.Clear();
            if (all.IsChecked == true) selected.UnionWith(candidates);
            all.Content = $"全选    {selected.Count} / {candidates.Length}";
            dialog.IsPrimaryButtonEnabled = selected.Count > 0;
        };
        try
        {
            if (await dialog.ShowAsync() == ContentDialogResult.Primary) return selected;
        }
        catch (Exception e) when (!managing && e is (System.Runtime.InteropServices.COMException or InvalidOperationException))
        {
            // 启动扫描可能与详情弹窗同时完成。保留候选项，稍后仍可从目录卡片确认。
            window.Model.Notify("发现新游戏，请在本地游戏页面选择添加。", InfoBarSeverity.Informational);
        }
        return [];
    }

    private Grid Row(LocalInstall item, bool compact = false)
    {
        var row = (Grid)((DataTemplate)Resources["InstallRow"]).LoadContent();
        var game = catalog.FirstOrDefault(g => g.Appid == item.AppId);
        var title = game?.Title ?? $"AppID {item.AppId}";
        var label = (TextBlock)row.FindName("NameLabel");
        label.Text = library.CopyName(item.AppId, item.Directory) is { } alias ? $"{alias}（{title}）" : title;
        ((TextBlock)row.FindName("PathLabel")).Text = item.Directory;
        var preview = (Grid)row.FindName("Preview");
        var banner = (Image)row.FindName("Banner");
        var mark = (Image)row.FindName("Mark");
        if (compact)
        {
            label.FontSize = 15;
            ((TextBlock)row.FindName("PathLabel")).FontSize = 12;
            preview.Width = 108;
            preview.Height = 44;
            preview.CornerRadius = new CornerRadius(6);
            mark.Width = 54;
            mark.Height = 36;
            row.MinHeight = 54;
        }
        else
        {
            row.Padding = new Thickness(0, 0, 16, 0);
            row.SizeChanged += (_, args) => preview.Width = Math.Clamp(args.NewSize.Width * .31, 144, 246);
        }
        if (game == null) preview.Visibility = Visibility.Collapsed;
        else row.Loaded += async (_, _) =>
        {
            var logo = covers.GetThumbnailAsync(game, true);
            var artwork = covers.GetThumbnailAsync(game, false);
            var pending = !artwork.IsCompleted || !logo.IsCompleted;
            banner.Source = await artwork;
            mark.Source = await logo;
            if (pending && preview.IsLoaded) Motion.Enter(preview, 0, 355, .16f);
            preview.Visibility = banner.Source == null && mark.Source == null ? Visibility.Collapsed : Visibility.Visible;
        };
        return row;
    }

    private bool visible;
    private bool needsRender;
    private LocalInstall[] displayed = [];

    internal void SetVisible(bool show, bool release = false)
    {
        visible = show;
        if (release)
        {
            Folders.Children.Clear();
            needsRender = true;
        }
        if (visible && needsRender) Render();
    }

    private void RefreshOrder()
    {
        if (lifetime.IsCancellationRequested || roots.Any(r => !scans.ContainsKey(r.Path))) return;
        if (!visible) { needsRender = true; return; }
        var order = library.LocalOrder();
        if (!displayed.SequenceEqual(roots.SelectMany(r => Ordered(r, order)))) Render();
    }

    private IEnumerable<LocalInstall> Ordered(LocalRoot root, Dictionary<uint, int> order) =>
        scans[root.Path].Found.Intersect(root.Games)
            .OrderBy(game => order.GetValueOrDefault(game.AppId, int.MaxValue))
            .ThenBy(game => game.Directory, StringComparer.OrdinalIgnoreCase);

    private void Render()
    {
        if (roots.Any(r => !scans.ContainsKey(r.Path))) return;
        library.SetLocalGames(roots.SelectMany(r => scans[r.Path].Found.Intersect(r.Games)));
        needsRender = !visible || covers.Suspended;
        if (needsRender) return;
        collapsed.IntersectWith(roots.Select(root => root.Path));
        var order = library.LocalOrder();
        Folders.Children.Clear();
        var installed = new List<LocalInstall>();
        foreach (var root in roots)
        {
            var scan = scans[root.Path];
            var active = Ordered(root, order).ToArray();
            installed.AddRange(active);
            var pending = scan.Found.Count(g => !root.IsBlocked(g) && !root.Games.Contains(g));
            var menu = new MenuFlyout();
            void Action(string text, string glyph, Func<Task> command)
            {
                var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
                item.Click += async (_, _) => await RunAsync(command);
                menu.Items.Add(item);
            }
            Action("打开目录", "\uE8B7", async () =>
            {
                var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(root.Path);
                if (!await Windows.System.Launcher.LaunchFolderAsync(folder))
                    window.Model.Notify("无法打开目录。", InfoBarSeverity.Warning);
            });
            if (!LocalGames.IsRoot(root.Path))
                Action("重新扫描", "\uE72C", () => ScanAsync([root]));
            Action("管理屏蔽", "\uE711", () => ManageBlockedAsync(root));
            Action("更改目录", "\uE70F", () => PickAsync(root));
            menu.Items.Add(new MenuFlyoutSeparator());
            Action("移除目录", "\uE74D", () => RemoveAsync(root));

            var section = new SettingsSection();
            var status = active.Length > 0 ? $"{active.Length} 个安装目录" : "未发现游戏";
            if (pending > 0) status = $"{pending} 个待添加";
            else if (scan.Issues.Count > 0) status = "扫描有异常";
            else if (active.Length == 0 && root.Blocked.Length > 0) status = $"已屏蔽 {root.Blocked.Length} 个副本";
            section.ExpansionChanged += expanded =>
            {
                if (expanded) collapsed.Remove(root.Path);
                else collapsed.Add(root.Path);
            };
            var body = new StackPanel();
            if (pending > 0)
            {
                var review = new Button { Content = "选择要添加的游戏", Margin = new Thickness(16, 10, 16, 10), CornerRadius = new CornerRadius(8) };
                review.Click += async (_, _) => await RunAsync(() => ScanAsync([root]));
                body.Children.Add(review);
            }
            bool first = true;
            foreach (var game in active)
            {
                var row = Row(game);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                if (!first) ((Border)row.FindName("Divider")).Visibility = Visibility.Visible;
                first = false;
                var unlink = new Button
                {
                    Content = "解除关联", CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Center
                };
                Motion.Feedback(unlink);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                if (!library.IsSteamDirectory(game.AppId, game.Directory))
                {
                    var shortcut = new Button { Content = "创建桌面快捷方式", CornerRadius = new CornerRadius(8) };
                    Motion.Feedback(shortcut);
                    shortcut.Click += (_, _) => CreateShortcut(game);
                    buttons.Children.Add(shortcut);
                }
                Grid.SetColumn(buttons, 2);
                unlink.Click += async (_, _) => await RunAsync(() => UnlinkAsync(root, game));
                buttons.Children.Add(unlink);
                row.Children.Add(buttons);
                body.Children.Add(row);
            }
            foreach (var issue in scan.Issues)
                body.Children.Add(new TextBlock { Text = $"{issue.Message} · {issue.Directory}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 10, 16, 10) });
            var empty = body.Children.Count == 0;
            section.ConfigureDirectory(root.Path, empty ? "" : scan.Warning ?? status, menu);
            if (empty)
                body.Children.Add(new TextBlock { Text = scan.Warning ?? status, Margin = new Thickness(16, 12, 16, 12), TextWrapping = TextWrapping.Wrap, Opacity = .72 });
            section.Body = body;
            if (!collapsed.Contains(root.Path)) section.ExpandInitially();
            Folders.Children.Add(section);
        }
        displayed = installed.ToArray();
    }
}
