namespace KairosoftGameToolbox.Core;

public static class AppPaths
{
    public static string Root
    {
        get
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!Path.IsPathFullyQualified(local)) throw new IOException("无法定位本地应用数据目录。");
            return Path.Combine(local, "KairoGamesToolbox");
        }
    }

    public static string Settings => Path.Combine(Root, "Settings", "appearance.json");
    public static string Catalog => Path.Combine(Root, "Cache", "Catalog", "games.json");
    public static string Covers => Path.Combine(Root, "Cache", "Covers");

    public static void CheckDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("目录不可用或指向其他位置。");
    }
}
