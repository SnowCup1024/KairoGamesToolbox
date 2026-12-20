using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Hosting;

namespace KairosoftGameToolbox.Views;

public sealed partial class LibraryPage
{
    private Source? QuickAction(LibraryTile tile)
    {
        if (tile.Game.Release.ComingSoon || tile.Section is not ("已安装" or "未安装"))
            return new("Steam 商店", null, Operation.Store);
        if (tile.Section == "未安装") return new("Steam 版", null, Operation.Install);
        return actions.Preferred(tile.Game.Appid, actions.Options(tile).FindAll(s => s.Action == Operation.Play));
    }

    private Grid? hovered;

    private void RefreshQuick()
    {
        if (hovered is { } grid) SetQuick(grid, true);
    }

    private void TileChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (sender is Grid { Children.Count: 3 } grid) SetQuick(grid, hovered == grid);
    }

    private void RevealQuick(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        if (hovered == null) model.Runtime.Changed += RefreshQuick;
        hovered = (Grid)sender;
        RefreshQuick();
    }

    private void HideQuick(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) =>
        TileUnloaded(sender, args);

    private void TileUnloaded(object sender, RoutedEventArgs args)
    {
        if (!ReferenceEquals(sender, hovered)) return;
        model.Runtime.Changed -= RefreshQuick;
        hovered = null;
        covers.CancelWarmup();
        SetQuick((Grid)sender, false);
    }

    private void SetQuick(Grid grid, bool visible)
    {
        var button = (Button)grid.Children[1];
        var star = (Button)grid.Children[2];
        if (!visible || grid.DataContext is not LibraryTile tile)
        {
            star.Visibility = button.Visibility = Visibility.Collapsed;
            return;
        }
        var saved = model.IsFavorite(tile.Game.Appid);
        var icon = (FontIcon)((Border)star.Content).Child;
        icon.Glyph = saved ? "\uE735" : "\uE734";
        icon.Foreground = new SolidColorBrush(saved ? Microsoft.UI.Colors.Gold : Microsoft.UI.Colors.White);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(star, saved ? "取消收藏" : "收藏游戏");
        var source = QuickAction(tile);
        var (glyph, label) = source?.Action switch
        {
            Operation.Store => ("\uE8A7", "在 Steam 商店查看"),
            Operation.Install => ("\uE896", "安装游戏"),
            _ => ("\uE768", "启动游戏")
        };
        ((FontIcon)((Border)button.Content).Child).Glyph = glyph;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        button.IsEnabled = source != null && (source.Action != Operation.Play ||
            source.Path is { } path && model.Runtime.Status(path) == null);
        if (button.Visibility == Visibility.Visible) return;
        star.Visibility = button.Visibility = Visibility.Visible;
        Motion.Enter(star, -8, 350, 0, .76f);
        Motion.Enter(button, -6, 305, 0, .8f);
    }

    private void FavoriteClick(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryTile tile }) return;
        if (!model.ToggleFavorite(tile.Game.Appid))
        {
            SyncWarning?.Invoke("无法保存收藏，请检查设置目录。");
            return;
        }
        rendered = null;
        Render();
    }

    private async void QuickClick(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryTile tile } button || QuickAction(tile) is not { } source) return;
        var id = tile.Game.Appid;
        await actions.ExecuteAsync(id, source, () => button.IsLoaded &&
            button.DataContext is LibraryTile current && current.Game.Appid == id && QuickAction(current) == source);
    }

    private void CardMenu(UIElement sender, Microsoft.UI.Xaml.Input.ContextRequestedEventArgs args)
    {
        if (sender is not Grid grid || grid.Children[0] is not Button { DataContext: LibraryTile tile } card) return;
        args.Handled = true;
        var id = tile.Game.Appid;
        var menu = new MenuFlyout();
        bool Current() => card.IsLoaded && card.DataContext is LibraryTile active && active.Game.Appid == id;
        MenuFlyoutItem Add(string text, string glyph, Action click)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += (_, _) => { if (Current()) click(); };
            menu.Items.Add(item);
            return item;
        }

        var versions = actions.Options(tile).FindAll(s => s.Action == Operation.Play);
        if (tile.Section == "已安装" && !tile.Game.Release.ComingSoon)
        {
            var choice = actions.Preferred(id, versions);
            var play = Add("启动游戏", "\uE768", async () =>
            {
                if (choice is { } source) await actions.ExecuteAsync(id, source, Current);
            });
            var folder = Add("打开游戏目录", "\uE8B7", async () =>
            {
                if (choice?.Path is { } path) await actions.OpenFolderAsync(path);
            });
            void Update()
            {
                play.IsEnabled = choice?.Path is { } path && model.Runtime.Status(path) == null;
                folder.IsEnabled = choice?.Path != null;
            }
            menu.Items.Add(new MenuFlyoutSeparator());
            foreach (var version in versions)
            {
                var item = new RadioMenuFlyoutItem
                {
                    Text = version.Name, GroupName = "LaunchVersion", IsChecked = version == choice
                };
                if (version.Local) ToolTipService.SetToolTip(item, version.Path);
                item.Click += (_, _) =>
                {
                    if (!Current()) return;
                    KeepOpen(menu);
                    choice = version;
                    if (!model.SelectSource(id, version.Key))
                        SyncWarning?.Invoke("已切换游戏版本，但无法保存选择。");
                    Update();
                    RefreshQuick();
                };
                menu.Items.Add(item);
            }
            if (versions.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
            Update();
            menu.Opened += (_, _) => model.Runtime.Changed += Update;
            menu.Closed += (_, _) => model.Runtime.Changed -= Update;
        }
        else if (tile.Section == "未安装" && !tile.Game.Release.ComingSoon)
        {
            Add("安装游戏", "\uE896", async () => await actions.ExecuteAsync(id, new("Steam 版", null, Operation.Install), Current));
            menu.Items.Add(new MenuFlyoutSeparator());
        }
        Add("查看游戏详情", "\uE946", () => OpenDetails(card));
        Add("在 Steam 商店查看", "\uE8A7", async () => await actions.OpenStoreAsync(id));
        if (args.TryGetPosition(card, out var point)) menu.ShowAt(card, point);
        else menu.ShowAt(card);
    }
}
