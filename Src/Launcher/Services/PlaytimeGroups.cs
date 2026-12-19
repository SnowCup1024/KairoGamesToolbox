using System.Text.Json;
using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

// 只维护路径的分组关系。原始时间段始终按实际启动的目录写入。
internal sealed class PlaytimeGroups
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<uint, string[][]> groups = [];
    private readonly HashSet<uint> unreadable = [];
    private static string FileFor(uint id) => Path.Combine(AppPaths.Root, "Data", "Playtime", $"{id}.groups.json");

    private string[][] Load(uint id)
    {
        if (groups.TryGetValue(id, out var saved)) return saved;
        try
        {
            var data = JsonSerializer.Deserialize<string[][]>(File.ReadAllText(FileFor(id)));
            var unique = new HashSet<string>(Paths);
            if (data == null || data.Any(g => g == null || g.Length < 2 ||
                g.Any(p => !Path.IsPathFullyQualified(p) || !unique.Add(p)))) throw new InvalidDataException();
            return groups[id] = data;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception ex)
        {
            unreadable.Add(id);
            BetaLog.Write("无法读取本地计时分组", ex);
        }
        return groups[id] = [];
    }

    public string Key(uint id, string path) =>
        Load(id).FirstOrDefault(g => g.Contains(path, Paths))?[0] ?? path;

    public List<PlaySource> Combine(uint id, List<PlaySource> rows, IEnumerable<string> current)
    {
        if (Load(id).Length == 0) return rows;
        var active = current.ToHashSet(Paths);
        return rows.GroupBy(r => Key(id, r.Directory!), Paths).Select(g =>
        {
            var labels = g.Select(r => r.Directory!).Where(active.Contains).ToArray();
            return new PlaySource(string.Join("\n", labels.Length > 0 ? labels : g.Select(r => r.Directory!)),
                g.Sum(r => r.Seconds), g.Sum(r => r.Recent), g.Max(r => r.Last));
        }).ToList();
    }

    public void Merge(uint id, IEnumerable<string> directories)
    {
        var previous = Load(id);
        if (unreadable.Contains(id)) throw new InvalidDataException();
        var paths = directories.ToHashSet(Paths);
        var next = previous.ToList();
        foreach (var group in previous.Where(g => paths.Overlaps(g)))
        {
            paths.UnionWith(group);
            next.Remove(group);
        }
        if (paths.Count < 2) return;
        next.Add(paths.ToArray());
        var path = FileFor(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(next));
            File.Move(temp, path, true);
            groups[id] = next.ToArray();
        }
        finally { File.Delete(temp); }
    }
}
