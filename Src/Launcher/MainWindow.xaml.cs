using KairosoftGameToolbox.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace KairosoftGameToolbox;

public sealed partial class MainWindow : Window
{
    public ShellViewModel Model { get; }

    public MainWindow(ShellViewModel model)
    {
        Model = model;
        InitializeComponent();
        var text = ShellText.Current;
        Title = AppName.Text = ProductVersion.IsBeta ? $"{text.Title}（{ProductVersion.Display}）" : text.Title;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        if (Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
            Root.Background = null;
        }

        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Math.Min(area.Width, 1280);
            presenter.PreferredMinimumHeight = Math.Min(area.Height, 720);
        }
        var width = Math.Min(area.Width, 1280);
        var height = Math.Min(area.Height, 860);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2, width, height));

        LibraryItem.Content = Heading.Text = text.Library;
        LibraryMessage.Text = text.Message;
        SettingsItem.Content = text.Settings;
        void UpdatePaneToggle()
        {
            PaneChevron.Glyph = Nav.IsPaneOpen ? "\uE76B" : "\uE76C";
            PaneToggle.Content = Nav.IsPaneOpen ? text.Collapse : text.Expand;
            ToolTipService.SetToolTip(PaneToggle, PaneToggle.Content);
        }
        Nav.RegisterPropertyChangedCallback(NavigationView.IsPaneOpenProperty,
            (_, _) => UpdatePaneToggle());
        Nav.ItemInvoked += (_, args) =>
        {
            if (ReferenceEquals(args.InvokedItemContainer, PaneToggle))
                Nav.IsPaneOpen = !Nav.IsPaneOpen;
        };
        UpdatePaneToggle();
        AboutItem.Content = Views.AboutText.Current.Heading;
        ThemePicker.Header = text.Theme;
        ThemePicker.ItemsSource = text.Options;
        ThemePicker.SelectedIndex = (int)Model.Theme;
        ThemePicker.SelectionChanged += (_, _) =>
        {
            if (ThemePicker.SelectedIndex >= 0)
                Model.Theme = (ElementTheme)ThemePicker.SelectedIndex;
        };
        Nav.SelectedItem = LibraryItem;
        Nav.SelectionChanged += (_, args) =>
        {
            var showSettings = ReferenceEquals(args.SelectedItem, SettingsItem);
            var showAbout = ReferenceEquals(args.SelectedItem, AboutItem);
            if (showAbout) AboutHost.Content ??= new Views.AboutPage();
            PageBody.MaxWidth = showAbout ? 1286 : double.PositiveInfinity;
            PageBody.BorderThickness = showAbout ? new Thickness(1, 0, 1, 0) : new Thickness(0);
            Heading.Text = showAbout ? Views.AboutText.Current.Heading : showSettings ? text.Settings : text.Library;
            Library.Visibility = showSettings || showAbout ? Visibility.Collapsed : Visibility.Visible;
            AboutHost.Visibility = showAbout ? Visibility.Visible : Visibility.Collapsed;
            ThemePicker.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
        };
    }
}
