using Microsoft.UI.Xaml.Media.Imaging;
using System.Text.RegularExpressions;
using KairosoftGameToolbox.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace KairosoftGameToolbox.Views;

public sealed record AboutAction(string Icon, string Label, string Destination = "\uE8A7");
public sealed record UpdateEntry(string Title, string Date, List<string> Lines)
{
    public Visibility Connector { get; set; } = Visibility.Visible;
}

public sealed partial class AboutPage : UserControl
{
    private bool showInternal;

    public AboutPage()
    {
        InitializeComponent();
        using var stream = typeof(AboutPage).Assembly.GetManifestResourceStream("AppIcon.png")!;
        using var source = stream.AsRandomAccessStream();
        var image = new BitmapImage();
        image.SetSource(source);
        AppIcon.Source = image;
        NameLabel.Text = ShellText.Title;
        VersionButton.Content = ProductVersion.Display;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(VersionButton, "切换版本显示");
        Project.Content = new AboutAction("\uE80F", "项目主页");
        Releases.Content = new AboutAction("\uE896", "发行版");
        Issues.Content = new AboutAction("\uE939", "问题反馈");
        License.Content = new AboutAction("\uE8A5", "开源许可", "\uE76C");
        HistoryTitle.Text = "更新记录";
        LoadNotes();
    }

    private static string Read(string name)
    {
        using var stream = typeof(AboutPage).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private void LoadNotes()
    {
        var entries = new List<UpdateEntry>();
        string version = "";
        var histories = typeof(AboutPage).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith("-UpdateHistory.txt", StringComparison.Ordinal))
            .Select(Read);
        foreach (var raw in histories.SelectMany(text => text.Split('\n')))
        {
            var line = raw.Trim();
            if (line.StartsWith('v')) version = line.Split('（')[0];
            var match = Regex.Match(line, @"^第 (\d+) 轮（(.+)）$");
            if (match.Success)
            {
                var round = match.Groups[1].Value;
                entries.Add(new UpdateEntry($"{version}.{round}", match.Groups[2].Value, new()));
            }
            else if (line.StartsWith("- ") && entries.Count > 0)
            {
                var source = line[2..];
                entries[^1].Lines.Add(source);
            }
        }
        entries = entries.OrderByDescending(entry => entry.Date, StringComparer.Ordinal).ToList();
        if (entries.Count > 0) entries[^1].Connector = Visibility.Collapsed;
        Notes.ItemsSource = entries;
    }

    private void ToggleVersion(object sender, RoutedEventArgs args)
    {
        showInternal = !showInternal;
        VersionButton.Content = showInternal ? ProductVersion.Internal : ProductVersion.Display;
    }

    private static RichTextBlock LicenseBody()
    {
        var body = new RichTextBlock { IsTextSelectionEnabled = true, Margin = new Thickness(12, 0, 12, 0) };
        // GPL 纯文本以空格模拟居中。按段落恢复排版，保留示例中的显式换行。
        var license = Read("License.txt").ReplaceLineEndings("\n");
        foreach (var block in license.TrimEnd().Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var heading = block.StartsWith("          ", StringComparison.Ordinal);
            var example = block.StartsWith("    ", StringComparison.Ordinal);
            var lines = block.Split('\n').Select(line => line.Trim());
            var paragraph = new Paragraph
            {
                TextAlignment = heading ? TextAlignment.Center : TextAlignment.Left,
                Margin = new Thickness(0, 0, 0, 14)
            };
            paragraph.Inlines.Add(new Run { Text = string.Join(example ? "\n" : " ", lines) });
            body.Blocks.Add(paragraph);
        }
        return body;
    }

    private async void ShowLicense(object sender, RoutedEventArgs args)
    {
        await new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "GNU GPL v3.0",
            CloseButtonText = "关闭",
            Content = new ScrollViewer
            {
                MaxHeight = 420,
                HorizontalScrollMode = ScrollMode.Disabled,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = LicenseBody()
            }
        }.ShowAsync();
    }
}
