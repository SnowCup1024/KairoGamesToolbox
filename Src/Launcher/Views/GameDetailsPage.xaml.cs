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
        Stats.Visibility = tile.ShowPlaytime && tile.Playtime is
            ({ Minutes: > 0 } or { Fortnight: > 0 } or { LastPlayed: not null })
            ? Visibility.Visible : Visibility.Collapsed;

        if (previous != null && previous.CoverUrl == game.CoverUrl) return;
        var image = await covers.GetAsync(game);
        if ((DataContext as LibraryTile)?.Game.CoverUrl == game.CoverUrl) Cover.Source = image;
    }

    private void FitContent(object sender, SizeChangedEventArgs args)
    {
        Poster.Width = Math.Clamp(args.NewSize.Width * 0.28, 112, 220);
        Poster.Height = Poster.Width * 1.5;
        Overview.ColumnSpacing = args.NewSize.Width < 560 ? 16 : 28;
    }

    private void GoBack(object sender, RoutedEventArgs args) => back();

    private void HandleKey(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.Escape) return;
        args.Handled = true;
        back();
    }
}
