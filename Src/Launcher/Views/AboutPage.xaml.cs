using System.Globalization;
using System.Text.RegularExpressions;
using KairosoftGameToolbox.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media.Imaging;

namespace KairosoftGameToolbox.Views;

public sealed record AboutAction(string Icon, string Label, string Destination = "\uE8A7");
public sealed record UpdateEntry(string Title)
{
    public List<UpdatePush> Pushes { get; } = [];
    public Visibility Connector { get; set; } = Visibility.Visible;
}

public sealed record UpdatePush(DateTimeOffset? PushedAt = null, string Commit = "", Uri? CommitUri = null)
{
    public const string TimeFormat = "yyyy-MM-dd HH:mm:ss";
    public string Time => PushedAt?.ToLocalTime().ToString(TimeFormat, CultureInfo.InvariantCulture) ?? "本次更新";
    public Visibility LinkVisibility => CommitUri is null ? Visibility.Collapsed : Visibility.Visible;
    public List<string> Lines { get; } = [];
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
        Motion.Feedback(Project, hover: 1.018f);
        Motion.Feedback(Releases, hover: 1.018f);
        Motion.Feedback(Issues, hover: 1.018f);
        Motion.Feedback(License, hover: 1.018f);
    }

    private static string Read(string name)
    {
        using var stream = typeof(AboutPage).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private void LoadNotes()
    {
        var entries = typeof(AboutPage).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith("-UpdateHistory.md", StringComparison.Ordinal))
            .SelectMany(name => ReadNotes(Read(name)))
            .OrderByDescending(entry => entry.Pushes[^1].PushedAt ?? DateTimeOffset.MaxValue)
            .ToList();
        if (entries.Count > 0) entries[^1].Connector = Visibility.Collapsed;
        Notes.ItemsSource = entries;
    }

    private static IEnumerable<UpdateEntry> ReadNotes(string text)
    {
        UpdateEntry? entry = null;
        UpdatePush? push = null;
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                push?.Lines.Add(line[2..]);
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (entry is { Pushes.Count: > 0 }) yield return entry;
                entry = new UpdateEntry(line[3..]);
                push = null;
            }
            else if (entry is not null && line == "**本次更新**")
            {
                push = new UpdatePush();
                entry.Pushes.Add(push);
            }
            else if (entry is not null && Regex.Match(line,
                @"^(.+)（UTC） · 提交 \[`([0-9a-f]+)`\]\((https://github\.com/[^)]+)\)$") is { Success: true } meta &&
                DateTimeOffset.TryParseExact(meta.Groups[1].Value, UpdatePush.TimeFormat,
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var pushedAt))
            {
                push = new UpdatePush(pushedAt, meta.Groups[2].Value, new Uri(meta.Groups[3].Value));
                entry.Pushes.Add(push);
            }
        }
        if (entry is { Pushes.Count: > 0 }) yield return entry;
    }

    private void ToggleVersion(object sender, RoutedEventArgs args)
    {
        showInternal = !showInternal;
        Motion.Enter(VersionButton, 7, 330, .36f, .95f);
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
