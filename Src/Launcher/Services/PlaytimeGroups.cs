using System.Text.Json;
using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

// 只维护路径的分组关系。原始时间段始终按实际启动的目录写入。
internal sealed class PlaytimeGroups
{
    private sealed record State(string[][] Groups, string[][] Links);
    private readonly Dictionary<uint, string[][]> links = [];
    private readonly Lock gate = new();
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<uint, string[][]> groups = [];
    private readonly HashSet<uint> unreadable = [];
    private static string FileFor(uint id) => Path.Combine(AppPaths.Root, "Data", "Playtime", $"{id}.groups.json");

    internal void Warm(uint id) => Load(id);

    private string[][] Load(uint id)
    {
        lock (gate) return Read(id);
    }

    private string[][] Read(uint id)
    {
        if (groups.TryGetValue(id, out var saved)) return saved;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FileFor(id)));
            var legacy = doc.RootElement.ValueKind == JsonValueKind.Array;
            var state = legacy ? null : doc.RootElement.Deserialize<State>() ?? throw new InvalidDataException();
            var data = legacy ? doc.RootElement.Deserialize<string[][]>() : state!.Groups;
            var unique = new HashSet<string>(Paths);
            if (data == null || data.Any(g => g == null || g.Length < 2 ||
                g.Any(p => !Path.IsPathFullyQualified(p) || !unique.Add(p)))) throw new InvalidDataException();
            if (state != null)
            {
                unique.Clear();
                if (state.Links == null || state.Links.Any(link => link == null || link.Length < 2 ||
                    link.Any(p => !unique.Add(p)) || !data.Any(g => link.All(p => g.Contains(p, Paths)))))
                    throw new InvalidDataException();
                links[id] = state.Links;
            }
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

    // 8.16 的扁平数组没有历史标识。保留首个有效路径与失效记录的关系。
    private string[][] Links(uint id, IEnumerable<string> active)
    {
        var previous = Load(id);
        if (links.TryGetValue(id, out var saved)) return saved;
        var current = active.ToHashSet(Paths);
        return previous.Select(g => g.Where(current.Contains).Take(1).Concat(g.Where(p => !current.Contains(p))).ToArray())
            .Where(g => g.Length > 1).ToArray();
    }

    public bool CanSplit(uint id, string key, string[] active)
    {
        var group = Load(id).FirstOrDefault(g => Paths.Equals(g[0], key));
        if (group == null) return false;
        var keep = Links(id, active);
        return group.Where(p => active.Contains(p, Paths))
            .Select(p => keep.FirstOrDefault(l => l.Contains(p, Paths))?[0] ?? p).Distinct(Paths).Count() > 1;
    }

    public void Split(uint id, string key, string[] active)
    {
        if (!CanSplit(id, key, active)) return;
        var keep = Links(id, active);
        var previous = Load(id);
        var group = previous.First(g => Paths.Equals(g[0], key));
        var next = previous.Where(g => g != group).Concat(keep.Where(l => group.Contains(l[0], Paths))).ToArray();
        Save(id, next, keep);
    }

    public void Merge(uint id, string[] selected, HashSet<string> historical, string[] active)
    {
        var keep = Links(id, active).ToList();
        var directories = selected.Concat(historical);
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
        if (historical.Count > 0)
        {
            var permanent = historical.Append(selected[0]).ToHashSet(Paths);
            foreach (var group in previous.Where(g => historical.Contains(g[0]))) permanent.UnionWith(group);
            foreach (var link in keep.Where(l => permanent.Overlaps(l)).ToArray())
            {
                permanent.UnionWith(link);
                keep.Remove(link);
            }
            keep.Add(permanent.ToArray());
        }
        Save(id, next.ToArray(), keep.ToArray());
    }

    private void Save(uint id, string[][] next, string[][] permanent)
    {
        var path = FileFor(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new State(next, permanent)));
            File.Move(temp, path, true);
            lock (gate)
            {
                groups[id] = next;
                links[id] = permanent;
            }
        }
        finally { File.Delete(temp); }
    }
}
