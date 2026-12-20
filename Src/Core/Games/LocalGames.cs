using System.Text;
using System.Text.Json;

namespace KairosoftGameToolbox.Core.Games;

public sealed record LocalInstall(uint AppId, string Directory, string? Entry = null, string? ConfirmedTitle = null)
{
    public string Executable() => Path.Combine(Directory, Entry ?? LocalGames.DefaultEntry(AppId));
}
public sealed record LocalRoot(string Path, LocalInstall[] Games)
{
    public LocalInstall[] Blocked { get; init; } = [];

    public bool IsBlocked(LocalInstall item) => Blocked.Any(old => old.AppId == item.AppId &&
        old.Directory.Equals(item.Directory, StringComparison.OrdinalIgnoreCase));
}

public sealed class LocalScan(LocalRoot root)
{
    public LocalRoot Root { get; } = root;
    public List<LocalInstall> Found { get; } = [];
    public HashSet<string> UncheckedPaths { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? Warning { get; set; }

    // 路径或游戏身份任一改变，都需要重新确认。
    public bool Confirmed(LocalInstall item) => Root.Games.Any(old => old.AppId == item.AppId &&
        string.Equals(old.Entry, item.Entry, StringComparison.OrdinalIgnoreCase) &&
        old.Directory.Equals(item.Directory, StringComparison.OrdinalIgnoreCase));

    public LocalRoot Commit(HashSet<LocalInstall> selected)
    {
        var keep = Found.Where(g => Confirmed(g) || selected.Contains(g)).ToList();
        // 扫描不完整时保留未能检查的关联，但本次不视为已安装。
        if (Warning != null || UncheckedPaths.Count > 0)
            foreach (var old in Root.Games)
                if (!Found.Any(g => g.Directory.Equals(old.Directory, StringComparison.OrdinalIgnoreCase)))
                    keep.Add(old);
        return Root with { Games = keep.ToArray() };
    }
}

public static class LocalGames
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string FileName => Path.Combine(AppPaths.Root, "Settings", "local-games.json");

    public static string DefaultEntry(uint appId) => appId == 3905010 ? "OPGG.exe" : "KairoGames.exe";

    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // 入口和持久化记录均使用规范化的绝对路径。盘符根和共享根都没有父目录。
    public static bool IsRoot(string path) => Path.GetDirectoryName(path) is null;

    public static bool Includes(string root, string path) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static bool Overlap(string a, string b) => Includes(a, b) || Includes(b, a);

    public static LocalRoot[] Load()
    {
        if (!File.Exists(FileName)) return [];
        var roots = JsonSerializer.Deserialize<LocalRoot[]>(File.ReadAllText(FileName), Json) ?? throw new InvalidDataException();
        foreach (var root in roots)
        {
            if (root == null || !Path.IsPathFullyQualified(root.Path) || Normalize(root.Path) != root.Path ||
                root.Games == null || root.Blocked == null || root.Games.Concat(root.Blocked).Any(g =>
                    g == null || (g.Entry != null && !ValidEntry(g.Entry)) || g.AppId == 0 || string.IsNullOrWhiteSpace(g.Directory)
                    || !Includes(root.Path, g.Directory) || Normalize(g.Directory) != g.Directory))
                throw new InvalidDataException();
        }
        return roots;
    }

    public static void Save(LocalRoot[] roots)
    {
        var file = FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(roots, Json));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }

    public static LocalScan Scan(LocalRoot root, Game[] catalog, CancellationToken token)
    {
        var scan = new LocalScan(root);
        if (IsRoot(root.Path))
        {
            scan.Warning = "根目录已跳过，请更改为具体文件夹";
            return scan;
        }
        var known = root.Games.ToDictionary(g => g.Directory, StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(root.Path);
        while (pending.TryPop(out var path))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var folder = new DirectoryInfo(path);
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                {
                    if (path == root.Path) scan.Warning = "无法扫描目录链接";
                    continue;
                }
                var saved = known.GetValueOrDefault(path);
                bool found = false;
                foreach (var child in folder.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if ((child.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (child is DirectoryInfo) pending.Push(child.FullName);
                    else if (ValidEntry(child.Name) && (saved?.Entry != null
                        ? child.Name.Equals(saved.Entry, StringComparison.OrdinalIgnoreCase)
                        : File.Exists(Path.Combine(path, Path.GetFileNameWithoutExtension(child.Name) + "_Data", "app.info"))))
                    {
                        try
                        {
                            if (found) continue;
                            var item = Inspect(child.FullName, catalog, saved?.ConfirmedTitle == null ? null : saved);
                            scan.Found.Add(item);
                            found = true;
                        }
                        catch (InvalidDataException)
                        {
                            // 混合目录中的其他游戏直接跳过。已关联副本暂时无法识别时保留关联。
                            if (saved != null) scan.UncheckedPaths.Add(path);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            scan.UncheckedPaths.Add(path);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                if (path == root.Path)
                    scan.Warning = ex is UnauthorizedAccessException ? "无法访问" :
                        Directory.Exists(Path.GetPathRoot(path)) ? "目录不存在或不可用" : "驱动器不可用";
                else scan.UncheckedPaths.Add(path);
            }
        }
        scan.Found.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Directory, b.Directory));
        return scan;
    }

    public static string LaunchFile(LocalInstall install, Game[] catalog)
    {
        var file = install.Executable();
        if (Inspect(file, catalog, install.ConfirmedTitle == null ? null : install).AppId != install.AppId)
            throw new InvalidDataException("本地游戏与已确认的记录不符。");
        return file;
    }

    private static bool ValidEntry(string entry) => entry.Length > 4 && entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && entry.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    public static LocalInstall Inspect(string executable, Game[] catalog, LocalInstall? selected = null)
    {
        var folder = Normalize(Path.GetDirectoryName(executable)!);
        var entry = Path.GetFileName(executable);
        AppPaths.CheckDirectory(folder);
        if (!ValidEntry(entry) || IsRoot(folder) ||
            (File.GetAttributes(executable) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("请选择游戏主程序。");
        LocalInstall Result(uint id, string? manualTitle = null)
        {
            if (selected != null && selected.AppId != id)
                throw new InvalidDataException("所选游戏与目录中的游戏标识不一致。");
            return new(id, folder, entry.Equals(DefaultEntry(id), StringComparison.OrdinalIgnoreCase) ? null : entry, manualTitle);
        }
        static string Name(string text) => text.Trim().Normalize(NormalizationForm.FormKC);
        static string Read(string file)
        {
            var info = new FileInfo(file);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > 16384)
                throw new InvalidDataException("游戏标识文件异常");
            return File.ReadAllText(file);
        }
        var data = Path.Combine(folder, Path.GetFileNameWithoutExtension(entry) + "_Data");
        var info = Path.Combine(data, "app.info");
        if (!File.Exists(info) || (File.GetAttributes(data) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("缺少可读取的 app.info");
        using var lines = new StringReader(Read(info));
        if (!string.Equals(lines.ReadLine()?.Trim(), "Kairosoft", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("开发商标识不匹配");
        var title = Name(lines.ReadLine() ?? "");
        if (title.Length == 0) throw new InvalidDataException("缺少游戏名称");
        bool Matches(Game game, Func<string, bool> match) =>
            game.Names.Values.Any(match) || game.SteamNames?.Values.Any(match) == true;
        var matches = catalog.Where(g => Matches(g, text => !string.IsNullOrWhiteSpace(text)
            && Name(text).Equals(title, StringComparison.OrdinalIgnoreCase))).ToArray();

        // 先精确匹配。仅在没有命中时容忍排版差异，保留数字和有含义的符号。
        if (matches.Length == 0)
        {
            static string Key(string text) => new(Name(text).Where(c => !char.IsWhiteSpace(c)
                && !char.IsPunctuation(c) && c != '\u200B').Select(char.ToUpperInvariant).ToArray());
            var key = Key(title);
            var suffix = title.LastIndexOf('(');
            var bilingual = suffix > 0 && title.EndsWith(')');
            var primary = bilingual ? Key(title[..suffix]) : "";
            var english = bilingual ? Key(title[(suffix + 1)..^1]) : "";
            matches = catalog.Where(g => Matches(g, text =>
            {
                if (string.IsNullOrWhiteSpace(text)) return false;
                var alias = Key(text);
                return alias.Length > 0 && (alias == key ||
                    (alias == primary && english.Length > 0 && english == Key(g.English)));
            })).ToArray();
        }
        var file = Path.Combine(folder, "steam_appid.txt");
        if (File.Exists(file))
        {
            if (!uint.TryParse(Read(file).Trim(), out var id) || !catalog.Any(g => g.Appid == id))
                throw new InvalidDataException("AppID 无效或未收录");
            if (matches.Length > 0 && !matches.Any(g => g.Appid == id))
                throw new InvalidDataException("游戏名称与 AppID 不一致");
            return Result(id);
        }
        if (matches.Length != 1 && selected != null && catalog.Any(g => g.Appid == selected.AppId) &&
            (selected.ConfirmedTitle == null || selected.ConfirmedTitle == title) &&
            (matches.Length == 0 || matches.Any(g => g.Appid == selected.AppId)))
            return Result(selected.AppId, title);
        if (matches.Length != 1) throw new InvalidDataException("无法唯一匹配游戏名称");
        return Result(matches[0].Appid);
    }
}
