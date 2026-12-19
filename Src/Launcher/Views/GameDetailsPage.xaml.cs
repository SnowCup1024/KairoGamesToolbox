using KairosoftGameToolbox.Services;
using KairosoftGameToolbox.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace KairosoftGameToolbox.Views;

public sealed partial class GameDetailsPage : UserControl
{
    private readonly CoverService covers;
    private readonly Action back;

    public GameDetailsPage(CoverService covers, Action back)
    {
        this.covers = covers;
        this.back = back;
        InitializeComponent();
        Loaded += (_, _) => Back.Focus(FocusState.Programmatic);
    }

    public async void Display(LibraryTile tile)
    {
        var game = tile.Game;
        var previous = (DataContext as LibraryTile)?.Game;
        DataContext = tile;
        English.Visibility = game.English == game.Title ? Visibility.Collapsed : Visibility.Visible;
        Introduction.Visibility = string.IsNullOrWhiteSpace(game.Description) ? Visibility.Collapsed : Visibility.Visible;
        Store.NavigateUri = new Uri($"https://store.steampowered.com/app/{game.Appid}/");

        var labels = new List<string>();
        if (tile.Section.Length > 0) labels.Add(tile.Section);
        if (tile.SteamOwned) labels.Add("Steam 版");
        if (tile.Local) labels.Add("本地游戏");
        if (game.Release.ComingSoon) labels.Add("即将推出");
        Status.Text = string.Join("   ·   ", labels);
        Status.Visibility = labels.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Stats.Visibility = tile.ShowPlaytime ? Visibility.Visible : Visibility.Collapsed;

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
            }
            else
            {
                Hero.Source = art?.Image;
                Blur.Source = art?.Background;
                Banner.Visibility = art == null ? Visibility.Collapsed : Visibility.Visible;
            }
        }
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
        Metadata.Margin = new Thickness(0, width < 640 ? 12 : 0, 0, 0);
        Grid.SetColumn(Metadata, width < 640 ? 0 : 1);
        Grid.SetRow(Metadata, width < 640 ? 1 : 0);
    }

    private void GoBack(object sender, RoutedEventArgs args) => back();

    private void HandleKey(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.Escape) return;
        args.Handled = true;
        back();
    }
}
