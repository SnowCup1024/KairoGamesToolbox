using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using KairosoftGameToolbox.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KairosoftGameToolbox.Views;

internal record AboutText(string Heading, string History, string Project, string Releases,
    string Issues, string License, string Close, string Switch, string Round, string Language)
{
    public static AboutText Current { get; } = CultureInfo.CurrentUICulture.Name switch
    {
        "zh-TW" or "zh-HK" or "zh-MO" or "zh-Hant" => new("關於", "更新記錄", "專案首頁", "發行版本",
            "回報問題", "授權條款", "關閉", "切換版本顯示", "第 {0} 輪", "zh-TW"),
        var lang when lang.StartsWith("zh") => new("关于", "更新记录", "项目主页", "发行版",
            "问题反馈", "开源许可", "关闭", "切换版本显示", "第 {0} 轮", "zh-CN"),
        var lang when lang.StartsWith("ja") => new("バージョン情報", "更新履歴", "プロジェクト", "リリース",
            "問題を報告", "ライセンス", "閉じる", "バージョン表示を切り替え", "第 {0} 回", "ja"),
        _ => new("About", "What's new", "Project", "Releases", "Report an issue",
            "License", "Close", "Switch version format", "Round {0}", "en")
    };
}

public sealed partial class AboutPage : UserControl
{
    private readonly AboutText text = AboutText.Current;
    private bool showInternal;

    public AboutPage()
    {
        InitializeComponent();
        NameLabel.Text = ShellText.Current.Title;
        VersionButton.Content = ProductVersion.Display;
        ToolTipService.SetToolTip(VersionButton, text.Switch);
        Project.Content = text.Project;
        Releases.Content = text.Releases;
        Issues.Content = text.Issues;
        License.Content = text.License;
        HistoryTitle.Text = text.History;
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
        var translations = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string,string>>>(Read("History.json"))!;
        var entries = new List<(string Title, List<string> Lines)>();
        string version = "";
        foreach (var raw in Read("History.txt").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('v')) version = line.Split('（')[0];
            var match = Regex.Match(line, @"^第 (\d+) 轮（(.+)）$");
            if (match.Success)
            {
                var round = string.Format(text.Round, match.Groups[1].Value);
                entries.Add(($"{version}   ·   {round}   ·   {match.Groups[2].Value}", new()));
            }
            else if (line.StartsWith("- ") && entries.Count > 0)
            {
                var source = line[2..];
                var localized = translations.GetValueOrDefault(source)?.GetValueOrDefault(text.Language);
                entries[^1].Lines.Add(localized ?? source);
            }
        }
        foreach (var entry in entries)
        {
            Notes.Children.Add(new TextBlock { Text = entry.Title, TextWrapping = TextWrapping.Wrap,
                Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                Margin = new Thickness(0, Notes.Children.Count == 0 ? 0 : 16, 0, 2) });
            foreach (var line in entry.Lines)
                Notes.Children.Add(new TextBlock { Text = "•  " + line, TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true });
        }
    }

    private void ToggleVersion(object sender, RoutedEventArgs args)
    {
        showInternal = !showInternal;
        VersionButton.Content = showInternal ? ProductVersion.Internal : ProductVersion.Display;
    }

    private async void ShowLicense(object sender, RoutedEventArgs args)
    {
        await new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "GNU GPL v3.0",
            CloseButtonText = text.Close,
            Content = new ScrollViewer
            {
                MaxHeight = 420,
                Content = new TextBlock { Text = Read("License.txt"), TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true }
            }
        }.ShowAsync();
    }
}
