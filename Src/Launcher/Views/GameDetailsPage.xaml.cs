using KairosoftGameToolbox.Core.Games;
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
    private readonly GameActions actions;
    private List<Source> sources = [];
    private Source? selected;
    private bool requesting;

    public GameDetailsPage(CoverService covers, Action back, LibraryViewModel model, Action<string> warn)
    {
        this.covers = covers;
        this.back = back;
        this.model = model;
        this.warn = warn;
        actions = new(model, warn);
        InitializeComponent();
        Motion.Feedback(Launch, ActionDisc, 1.11f);
        Motion.Feedback(Back);
        Launch.SizeChanged += (_, _) => FitLaunchLogo();
        ModMenus.Changed += () => ModShortcutLabel.Text = ModMenus.Current.ToString();
        ActionTitle.SizeChanged += (_, _) => FitLaunchLogo();
        Loaded += async (_, _) =>
        {
            Back.Focus(FocusState.Programmatic);
            Motion.Enter(LaunchCard, 20, 270, .46f);
            Motion.Enter(InfoCards, 24, 305, .4f);
            Motion.Enter(Stats, 30, 340, .36f);
            model.Runtime.Changed += UpdateAction;
            model.Clock.Updated += RefreshTime;
            await model.Runtime.RefreshAsync();
        };
        Unloaded += (_, _) =>
        {
            artwork?.Cancel();
            modRequest?.Cancel();
            modGame = 0;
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

    private CancellationTokenSource? artwork;

    internal void SuspendImages()
    {
        artwork?.Cancel();
        Hero.Source = Blur.Source = Logo.Source = null;
    }

    public async void Display(LibraryTile tile, bool reload = false)
    {
        var game = tile.Game;
        var previous = (DataContext as LibraryTile)?.Game;
        DataContext = tile;
        ModTitle.Text = game.Title + " · 悬浮面板";
        ModShortcutLabel.Text = ModMenus.Current.ToString();
        English.Visibility = game.English == game.Title ? Visibility.Collapsed : Visibility.Visible;
        Description.Visibility = Show(!string.IsNullOrWhiteSpace(game.Description));
        Stats.Display(model.Sources(tile), tile.Section == "已安装");
        UpdateSources(tile);
        if (covers.Suspended) return;
        if (!reload && previous != null && previous.HeroUrl == game.HeroUrl && previous.LogoUrl == game.LogoUrl) return;
        if (previous?.HeroUrl != game.HeroUrl) Banner.Visibility = Visibility.Collapsed;
        Logo.Source = null;
        artwork?.Cancel();
        using var request = new CancellationTokenSource();
        artwork = request;
        try { await Task.WhenAll(LoadAsync(false), LoadAsync(true)); }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (artwork == request) artwork = null; }

        async Task LoadAsync(bool logo)
        {
            var art = await covers.GetArtworkAsync(game, logo, request.Token);
            if (request.IsCancellationRequested || covers.Suspended) return;
            if (DataContext is not LibraryTile current || current.Game.HeroUrl != game.HeroUrl ||
                current.Game.LogoUrl != game.LogoUrl) return;
            if (logo)
            {
                Logo.Source = art?.Image;
                if (art != null && IsLoaded) Motion.Enter(Logo, 14, 245, 0, .93f);
            }
            else
            {
                Hero.Source = art?.Image;
                Blur.Source = art?.Background;
                ApplyArtworkColor(art?.Accent ?? Color.FromArgb(255, 94, 107, 123));
                Banner.Visibility = art == null ? Visibility.Collapsed : Visibility.Visible;
                if (art != null && IsLoaded) Motion.Enter(Banner, 0, 215, .12f);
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
        Grid.SetColumn(InfoCards, narrow ? 0 : 1);
        Grid.SetRow(InfoCards, narrow ? 1 : 0);
    }

    private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateSources(LibraryTile tile)
    {
        var id = tile.Game.Appid;
        var previous = sources;
        sources = actions.Options(tile);
        if (previous.SequenceEqual(sources) && modGame == id) return;
        modGame = id;
        SourceList.Children.Clear();
        var choice = actions.Preferred(id, sources.FindAll(s => s.Action == Operation.Play)) ?? sources[0];
        if (selected?.Action == Operation.Install && sources.Find(s => s.Action == Operation.Install) is { } install)
            choice = install;
        Select(choice);
        foreach (var source in sources)
            AddSource(id, source, source.Action != Operation.Store);
    }

    private void Select(Source? source)
    {
        selected = source;
        RefreshMod();
        Store.Visibility = Show(source?.Action != Operation.Store);
        UpdateAction();
    }

    private void UpdateAction()
    {
        var source = selected;
        var state = source is { Action: Operation.Play, Path: { } path } ? model.Runtime.Status(path) : null;
        Launch.IsEnabled = !modBusy && !requesting && source != null && state == null;
        UpdateModButtons();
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
            folder.Click += async (_, _) => await actions.OpenFolderAsync(source.Path);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            if (source.Local)
            {
                var edit = new Button
                {
                    Width = 36, Height = 36, Padding = new Thickness(0), CornerRadius = new CornerRadius(8),
                    Content = new FontIcon { Glyph = "\uE70F", FontSize = 16 }
                };
                ToolTipService.SetToolTip(edit, "重命名");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(edit, $"重命名 {label}");
                Motion.Feedback(edit);
                edit.Click += async (_, _) => await RenameAsync(id, source.Path);
                tools.Children.Add(edit);
            }
            tools.Children.Add(folder);
            Grid.SetColumn(tools, 1);
            row.Children.Add(tools);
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
                Motion.Enter(ActionTitle, 8, 340, .3f, .96f);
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

    private async Task RenameAsync(uint id, string path)
    {
        if (DataContext is not LibraryTile current) return;
        var input = new TextBox
        {
            MaxLength = 32, Text = model.CopyName(id, path) ?? "", CornerRadius = new(10),
            PlaceholderText = "输入副本名称", Padding = new Thickness(12, 9, 12, 9), FontSize = 16
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(input, "副本名称");
        var panel = new StackPanel { Spacing = 12, Width = Math.Clamp(XamlRoot.Size.Width - 96, 220, 382) };
        var preview = new Grid { CornerRadius = new(12), MinHeight = 86, Padding = new Thickness(16, 14, 16, 14),
            Background = LaunchSurface.Background };
        if (Hero.Source != null)
        {
            preview.Background = new ImageBrush { ImageSource = Hero.Source, Stretch = Stretch.UniformToFill };
            preview.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(155, 8, 14, 22)),
                Margin = new Thickness(-16, -14, -16, -14) });
        }
        var white = new SolidColorBrush(Microsoft.UI.Colors.White);
        preview.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 5,
            Children =
            {
                new TextBlock { Text = current.Game.Title, Foreground = white, FontSize = 18,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = path, Foreground = white, FontSize = 12, Opacity = .9, TextWrapping = TextWrapping.Wrap }
            }
        });
        panel.Children.Add(preview);
        var count = new TextBlock { FontSize = 12, Opacity = .65, HorizontalAlignment = HorizontalAlignment.Right,
            Text = $"{input.Text.Length} / 32" };
        input.TextChanged += (_, _) => count.Text = $"{input.Text.Length} / 32";
        panel.Children.Add(new Grid { Margin = new Thickness(0, 4, 0, -6), Children =
        {
            new TextBlock { Text = "副本名称", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, count
        } });
        panel.Children.Add(input);
        panel.Children.Add(new TextBlock { Text = "留空可恢复默认名称，游戏目录保持不变。", FontSize = 12, Opacity = .72, TextWrapping = TextWrapping.Wrap });
        var dialog = DialogDesign.Create(this, "重命名本地游戏", "\uE70F", panel, "保存");
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.Opened += (_, _) => { input.Focus(FocusState.Programmatic); input.SelectAll(); };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsLoaded ||
            DataContext is not LibraryTile tile || tile.Game.Appid != id) return;
        if (!model.RenameCopy(id, path, input.Text.Trim()))
        {
            warn("无法保存副本名称。");
            return;
        }
        UpdateSources(tile);
        RefreshTime(false);
    }

    private async void OpenStore(object sender, RoutedEventArgs args)
    {
        if (DataContext is LibraryTile tile) await actions.OpenStoreAsync(tile.Game.Appid);
    }

    private async void RunAction(object sender, RoutedEventArgs args)
    {
        if (DataContext is not LibraryTile tile) return;
        if (selected is not { } source) return;
        var id = tile.Game.Appid;
        requesting = true;
        UpdateAction();
        try { await actions.ExecuteAsync(id, source, () => IsLoaded && selected == source); }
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
