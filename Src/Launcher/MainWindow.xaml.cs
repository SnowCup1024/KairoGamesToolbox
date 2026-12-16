using KairosoftGameToolbox.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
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
        Title = AppName.Text = text.Title;
        VersionLabel.Text = ProductVersion.Display;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        if (Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
            Root.Background = null;
        }

        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min(area.Width, 1280);
        var height = Math.Min(area.Height, 860);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2, width, height));

        LibraryItem.Content = Heading.Text = text.Library;
        LibraryMessage.Text = text.Message;
        SettingsItem.Content = text.Settings;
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
            Heading.Text = showSettings ? text.Settings : text.Library;
            Library.Visibility = showSettings ? Visibility.Collapsed : Visibility.Visible;
            Settings.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
        };
    }
}
