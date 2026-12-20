using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.Services;

namespace KairosoftGameToolbox.ViewModels;

public sealed record LibraryTile(Game Game, string Section, SteamPlaytime? Playtime, bool SteamOwned, bool Local)
{
    public string Title => Game.Title;
    public double TotalSeconds { get; init; }
    public double RecentSeconds { get; init; }
    public DateTimeOffset? Latest { get; init; }

    public string Subtitle(bool compact)
    {
        if (TotalSeconds <= 0 && RecentSeconds <= 0 && Latest == null) return Game.DateLabel;
        var lines = new List<string>(3);
        if (TotalSeconds > 0) lines.Add($"游戏时间：{Summary(TotalSeconds)}");
        lines.Add(RecentSeconds > 0 ? $"（近两周：{Summary(RecentSeconds)}）" : compact ? "（近两周未启动）" : "（近两周没有启动游戏）");
        if (Latest is { } last)
            lines.Add(compact ? $"最近运行 {last.ToLocalTime():yyyy-MM-dd}" : $"最近运行时间 {last.ToLocalTime():yyyy年M月d日}");
        return string.Join('\n', lines);
    }
    public CoverTone Tone => Section switch
    {
        "已安装" => CoverTone.Original,
        "未安装" => CoverTone.Muted,
        _ => CoverTone.Gray
    };
    private static string Summary(double seconds) => seconds < 60 ? "不足1分钟" : Duration(seconds);
    public static string Duration(double seconds) => seconds switch
    {
        < 60 => $"{Math.Floor(seconds)}秒",
        < 3600 => $"{Math.Floor(seconds / 60)}分钟",
        _ => $"{seconds / 3600:0.#}小时"
    };
}
