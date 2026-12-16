using System.Globalization;

namespace KairosoftGameToolbox;

internal record ShellText(string Title, string Library, string Message, string Settings,
    string Theme, string[] Options, string Expand, string Collapse)
{
    public static ShellText Current => CultureInfo.CurrentUICulture.Name switch
    {
        "zh-TW" or "zh-HK" or "zh-MO" or "zh-Hant" => new("開羅遊戲工具箱", "遊戲庫",
            "此版本尚未載入遊戲目錄。", "設定", "應用程式主題", ["跟隨系統", "淺色", "深色"], "展開導覽列", "收合導覽列"),
        var lang when lang.StartsWith("zh") => new("开罗游戏工具箱", "游戏库",
            "此版本尚未加载游戏目录。", "设置", "应用主题", ["跟随系统", "浅色", "深色"], "展开导航栏", "收起导航栏"),
        var lang when lang.StartsWith("ja") => new("カイロゲームツールボックス", "ライブラリ",
            "このバージョンではゲーム一覧をまだ表示できません。", "設定", "テーマ", ["システム設定", "ライト", "ダーク"], "ナビゲーションを開く", "ナビゲーションを閉じる"),
        _ => new("Kairo Games Toolbox", "Library", "The game catalog is not available in this build.",
            "Settings", "App theme", ["Use system setting", "Light", "Dark"], "Expand navigation", "Collapse navigation")
    };
}
