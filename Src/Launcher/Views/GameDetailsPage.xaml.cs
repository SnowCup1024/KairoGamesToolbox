using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Games;
using System.Diagnostics;
using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace KairosoftGameToolbox.Views;

public sealed partial class GameDetailsPage : UserControl
{
    private readonly CoverService covers;
    private readonly Action back;

    private readonly LibraryViewModel model;
    private readonly Action<string> warn;
    private enum Operation { Play, Install, Store }
    private sealed record Source(string Name, string? Path, Operation Action, bool Local = false)
    {

        public string Key => Local ? Path! : "Steam";
    }
    private List<Source> sources = [];
    private Source? selected;
    private bool requesting;

    public GameDetailsPage(CoverService covers, Action back, LibraryViewModel model, Action<string> warn)
    {
        this.covers = covers;
        this.back = back;
        this.model = model;
        this.warn = warn;
        InitializeComponent();
        Motion.Feedback(Launch, ActionDisc, 1.075f);
        Motion.Feedback(Back);
        Launch.SizeChanged += (_, _) => FitLaunchLogo();
        ActionTitle.SizeChanged += (_, _) => FitLaunchLogo();
        Loaded += async (_, _) =>
        {
            Back.Focus(FocusState.Programmatic);
            Motion.Enter(LaunchCard, 13, 315, .62f);
            Motion.Enter(Introduction, 16, 365, .55f);
            Motion.Enter(Stats, 21, 415, .5f);
            model.Runtime.Changed += UpdateAction;
            model.Clock.Updated += RefreshTime;
            await model.Runtime.RefreshAsync();
        };
        Unloaded += (_, _) =>
        {
            model.Runtime.Changed -= UpdateAction;
            model.Clock.Updated -= RefreshTime;
        };
    }

    private void FitLaunchLogo()
    {
        var available = Launch.ActualWidth - ActionTitle.ActualWidth - 124;
        LaunchLogo.Visibility = Show(available >= 64);
        LaunchLogo.Width = Math.Clamp(available, 64, 116);
    }

    private void RefreshTime(bool refreshLibrary)
    {
        if (!refreshLibrary && DataContext is LibraryTile tile)
            Stats.Display(model.Sources(tile), tile.Section == "已安装");
    }

    public async void Display(LibraryTile tile)
    {
        var game = tile.Game;
        var previous = (DataContext as LibraryTile)?.Game;
        DataContext = tile;
        English.Visibility = game.English == game.Title ? Visibility.Collapsed : Visibility.Visible;
        Description.Visibility = Show(!string.IsNullOrWhiteSpace(game.Description));
        Stats.Display(model.Sources(tile), tile.Section == "已安装");
        UpdateSources(tile);
        if (previous != null && previous.HeroUrl == game.HeroUrl && previous.LogoUrl == game.LogoUrl) return;
        if (previous?.HeroUrl != game.HeroUrl) Banner.Visibility = Visibility.Collapsed;
        Logo.Source = null;
        await Task.WhenAll(LoadAsync(false), LoadAsync(true));

        async Task LoadAsync(bool logo)
        {
            var art = await covers.GetArtworkAsync(game, logo);
            if (DataContext is not LibraryTile current || current.Game.HeroUrl != game.HeroUrl ||
                current.Game.LogoUrl != game.LogoUrl) return;
            if (logo)
            {
                Logo.Source = art?.Image;
                if (art != null && IsLoaded) Motion.Enter(Logo, 8, 320, 0);
            }
            else
            {
                Hero.Source = art?.Image;
                Blur.Source = art?.Background;
                ApplyArtworkColor(art?.Accent ?? Color.FromArgb(255, 94, 107, 123));
                Banner.Visibility = art == null ? Visibility.Collapsed : Visibility.Visible;
                if (art != null && IsLoaded) Motion.Enter(Banner, 0, 280, .15f);
            }
        }
    }

    private void ApplyArtworkColor(Color accent)
    {
        Color Tone(byte alpha, double scale, int floor = 0) => Color.FromArgb(alpha,
            (byte)(floor + accent.R * scale), (byte)(floor + accent.G * scale), (byte)(floor + accent.B * scale));
        var shade = new LinearGradientBrush { StartPoint = new(0, .5), EndPoint = new(1, .5) };
        shade.GradientStops.Add(new GradientStop { Color = Tone(250, .23, 10) });
        shade.GradientStops.Add(new GradientStop { Offset = .38, Color = Tone(226, .32, 8) });
        shade.GradientStops.Add(new GradientStop { Offset = .83, Color = Tone(64, .38) });
        shade.GradientStops.Add(new GradientStop { Offset = 1, Color = Tone(36, .38) });
        LaunchSurface.Background = new SolidColorBrush(Tone(255, .64));
        LaunchShade.Background = shade;
        if (ActionDisc.Background is AcrylicBrush disc)
        {
            disc.TintColor = Tone(255, .65, 75);
            disc.FallbackColor = Tone(190, .54, 34);
        }
        var wash = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.9, 1) };
        wash.GradientStops.Add(new GradientStop { Color = Tone(47, 1) });
        wash.GradientStops.Add(new GradientStop { Offset = .57, Color = Tone(20, 1) });
        wash.GradientStops.Add(new GradientStop { Offset = 1, Color = Tone(0, 1) });
        SourceList.Background = wash;
        Stats.SetWash(wash);
    }

    private void FitContent(object sender, SizeChangedEventArgs args)
    {
        var width = args.NewSize.Width;
        if (width <= 0 || width == args.PreviousSize.Width) return;
        // 宽屏下同步增加横幅高度，让清晰主图至少占可用宽度的 84%。
        var height = Math.Max(Math.Clamp(width / 3, 176, 340), width * 0.84 / 4.6);
        Banner.Height = height;
        BannerClip.Rect = new Windows.Foundation.Rect(0, 0, width, height);
        Hero.Width = Math.Min(width * 1.25, height * 4.6);
        Hero.Height = height;
        Canvas.SetLeft(Hero, (width - Hero.Width) / 2);
        Blur.Width = Hero.Width * 1.5;
        Blur.Height = height;
        Canvas.SetLeft(Blur, (width - Blur.Width) / 2);
        Logo.Margin = new Thickness(Math.Clamp(width * 0.045, 18, 48), 0, 0, height * 0.06);
        Logo.Width = Math.Min(width * 0.28, 240);
        Logo.Height = height * 0.46;
        var narrow = width < 800;
        GameName.FontSize = narrow ? 30 : 38;
        English.MaxWidth = Math.Min(width, Body.MaxWidth) * 0.38;
        Body.Padding = narrow ? new Thickness(16) : new Thickness(32, 22, 32, 32);
        Cards.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 1, GridUnitType.Star);
        Cards.ColumnSpacing = narrow ? 0 : 16;
        Cards.RowSpacing = narrow ? 16 : 0;
        Grid.SetColumn(Introduction, narrow ? 0 : 1);
        Grid.SetRow(Introduction, narrow ? 1 : 0);
    }

    private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateSources(LibraryTile tile)
    {
        var id = tile.Game.Appid;
        var previous = sources;
        sources = [];
        if (tile.SteamOwned && model.Steam.Installed(id))
            sources.Add(new("Steam 版", model.Steam.InstallDirectory(id), Operation.Play));
        foreach (var copy in model.Copies(id))
            sources.Add(new("本地游戏", copy.Directory, Operation.Play, Local: true));
        if ((tile.SteamOwned || tile.Local) && !model.Steam.Installed(id) && !tile.Game.Release.ComingSoon)
            sources.Add(new("Steam 版", null, Operation.Install));
        if (sources.Count == 0)
            sources.Add(new(tile.Game.Release.ComingSoon ? "即将推出" :
                tile.Section.Length == 0 ? "Steam 商店" : tile.Section, null, Operation.Store));

        if (previous.SequenceEqual(sources)) return;
        SourceList.Children.Clear();
        var preferred = model.PreferredSource(id);
        var choice = sources.Find(s => s.Action == Operation.Play &&
            string.Equals(s.Key, preferred, StringComparison.OrdinalIgnoreCase));
        // 同步途中保留用户临时选中的安装入口，失效的启动偏好需要重新选择。
        if (selected?.Action == Operation.Install && sources.Find(s => !s.Local && s.Action != Operation.Store) is { } steam)
            choice = steam;
        else if (preferred == null || sources[0].Action != Operation.Play)
            choice = sources[0];

        Select(choice);
        foreach (var source in sources)
            AddSource(id, source, source.Action != Operation.Store);
    }

    private void Select(Source? source)
    {
        selected = source;
        Store.Visibility = Show(source?.Action != Operation.Store);
        UpdateAction();
    }

    private void UpdateAction()
    {
        var source = selected;
        var state = source is { Action: Operation.Play, Path: { } path } ? model.Runtime.Status(path) : null;
        Launch.IsEnabled = !requesting && source != null && state == null;
        if (state != null)
        {
            ActionTitle.Text = state;
            ActionIcon.Glyph = state == "启动中" ? "\uE895" : "\uE768";
            return;
        }
        (ActionTitle.Text, ActionIcon.Glyph) = source?.Action switch
        {
            Operation.Play => ("启动游戏", "\uE768"),
            Operation.Install => ("安装游戏", "\uE896"),
            Operation.Store => ("在 Steam 商店查看", "\uE8A7"),
            _ => ("选择启动来源", "\uE8AB")
        };
    }

    private void AddSource(uint id, Source source, bool selectable)
    {
        var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 8, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (SourceList.Children.Count > 0)
        {
            row.BorderBrush = Introduction.BorderBrush;
            row.BorderThickness = new Thickness(0, 1, 0, 0);
        }

        var label = source.Action switch
        {
            Operation.Install => "Steam 版（未安装）",
            Operation.Play when !source.Local => "Steam 版（建议）",
            _ => source.Name
        };
        var info = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = label, FontSize = 16, TextWrapping = TextWrapping.Wrap,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        if (source.Path != null)
        {
            if (source.Local)
                info.Children.Add(new TextBlock
                {
                    Text = source.Path, FontSize = 13, Opacity = 0.76, TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = !selectable
                });
            var folder = new Button
            {
                Width = 36, Height = 36, Padding = new Thickness(0), CornerRadius = new CornerRadius(8),
                Content = new FontIcon { Glyph = "\uE8B7", FontSize = 16 }
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(folder, "打开游戏目录 " + source.Path);
            if (!source.Local) ToolTipService.SetToolTip(folder, source.Path);
            Motion.Feedback(folder);
            folder.Click += async (_, _) => await OpenFolderAsync(source.Path);
            Grid.SetColumn(folder, 1);
            row.Children.Add(folder);
        }
        if (selectable)
        {
            var option = new RadioButton
            {
                Width = 20, MinWidth = 0, Height = 32, Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center, GroupName = "LaunchSource",
                IsChecked = source == selected
            };
            option.IsTabStop = sources.Count > 1 || selected == null;
            option.Checked += (_, _) =>
            {
                Select(source);
                Motion.Enter(ActionTitle, 5, 210, .4f);
                if (source.Action == Operation.Play && !model.SelectSource(id, source.Key))
                    warn("已切换启动来源，但无法保存选择。");
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(option, source.Local ? $"{label} {source.Path}" : label);
            var choice = new Grid { ColumnSpacing = 10, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            choice.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            choice.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            choice.Children.Add(option);
            Grid.SetColumn(info, 1);
            choice.Children.Add(info);
            choice.Tapped += (_, _) => option.IsChecked = true;
            row.Children.Insert(0, choice);
        }
        else row.Children.Insert(0, info);
        SourceList.Children.Add(row);
    }

    private async Task OpenFolderAsync(string path)
    {
        try
        {
            var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(path);
            if (!await Windows.System.Launcher.LaunchFolderAsync(folder)) warn("无法打开游戏目录。");
        }
        catch (Exception ex)
        {
            BetaLog.Write("打开游戏目录失败", ex);
            warn("游戏目录不可用，请刷新游戏库。");
        }
    }

    private async void OpenStore(object sender, RoutedEventArgs args)
    {
        if (DataContext is LibraryTile tile) await OpenStoreAsync(tile.Game.Appid);
    }

    private async Task OpenStoreAsync(uint id)
    {
        var client = new Uri($"steam://store/{id}");
        try
        {
            var support = await Windows.System.Launcher.QueryUriSupportAsync(client, LaunchQuerySupportType.Uri);
            if (support == LaunchQuerySupportStatus.Available &&
                await Windows.System.Launcher.LaunchUriAsync(client)) return;
        }
        catch (Exception ex) { BetaLog.Write($"Steam 商店协议调用失败 {id}", ex); }

        try
        {
            var web = new Uri($"https://store.steampowered.com/app/{id}/");
            if (await Windows.System.Launcher.LaunchUriAsync(web)) return;
        }
        catch (Exception ex) { BetaLog.Write($"浏览器打开 Steam 商店失败 {id}", ex); }
        warn("无法打开商店页面，请检查 Steam 客户端或默认浏览器。");
    }

    private async void RunAction(object sender, RoutedEventArgs args)
    {
        if (DataContext is not LibraryTile tile) return;
        if (selected is not { } source) return;
        var id = tile.Game.Appid;
        requesting = true;
        UpdateAction();
        try
        {
            if (source.Action == Operation.Play)
            {
                if (source.Path == null)
                {
                    warn("尚未获取 Steam 安装目录，请同步游戏库后再试。");
                    return;
                }
                var file = source.Local ? await model.ResolveLaunchFileAsync(new(id, source.Path))
                    : Path.Combine(source.Path, "KairoGames.exe");
                if (!IsLoaded || selected != source) return;
                await model.Runtime.StartAsync(file, async () =>
                {
                    if (!IsLoaded || selected != source) throw new OperationCanceledException();
                    if (source.Local)
                    {
                        var process = Process.Start(new ProcessStartInfo(file)
                        {
                            WorkingDirectory = source.Path, UseShellExecute = false
                        });
                        var pid = process?.Id ?? throw new InvalidOperationException();
                        if (model.IsSteamDirectory(id, source.Path))
                            process.Dispose();
                        else
                            model.Clock.Track(new(id, source.Path), process);
                        return pid;
                    }
                    if (!model.Steam.CurrentSession ||
                        !await Windows.System.Launcher.LaunchUriAsync(new Uri($"steam://run/{id}")))
                        throw new InvalidOperationException();
                    return null;
                });
                return;
            }
            if (source.Action == Operation.Store)
            {
                await OpenStoreAsync(id);
                return;
            }
            if (!model.Steam.CurrentSession)
            {
                warn("请先登录 Steam 并等待游戏库同步后再试。");
                return;
            }
            var uri = new Uri($"steam://install/{id}");
            if (!await Windows.System.Launcher.LaunchUriAsync(uri)) warn("无法打开 Steam 安装界面。");
            else model.Steam.WatchInstall(id);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            BetaLog.Write($"游戏操作失败 {id}", ex);
            warn(source.Local ? "无法启动本地游戏，请检查游戏文件并重新扫描。" : "操作失败，请检查 Steam 客户端。");
        }
        finally { requesting = false; UpdateAction(); }
    }
    private void GoBack(object sender, RoutedEventArgs args) => back();

    private void HandleKey(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.Escape) return;
        args.Handled = true;
        back();
    }
}
