using System.Text.Json;
using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Settings;

namespace KairosoftGameToolbox.Services;

internal static class ModMenus
{
    internal static readonly ModShortcut Default = new(true, true, false, 10);
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(AppPaths.Root, "Settings", "mods.json");
    private sealed record State(string Shortcut, string[] Roots);
    private static State? saved;
    internal static ModShortcut Current { get; private set; } = Default;
    internal static event Action? Changed;

    internal static void Load()
    {
        lock (Gate)
        {
            if (saved != null) return;
            var state = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath)) : new State(Default.ToString(), []);
            if (state?.Shortcut == null || state.Roots == null) throw new InvalidDataException();
            Current = ModShortcut.Parse(state.Shortcut);
            saved = state;
        }
    }

    private static void Write(string path, string content)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temp, content);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    private static void Save(State state)
    {
        Write(FilePath, JsonSerializer.Serialize(state));
        saved = state;
    }

    private static string Config(string root) => GameMod.Target(root, "BepInEx/config/" + ModShortcut.FileName);

    internal static void Deploy(string root, Action install)
    {
        lock (Gate)
        {
            Load();
            var path = Config(root);
            var original = File.Exists(path) ? File.ReadAllText(path) : null;
            if (!saved!.Roots.Contains(root, StringComparer.OrdinalIgnoreCase))
                Save(saved with { Roots = [.. saved.Roots, root] });
            Write(path, Current.ToString());
            try { install(); }
            catch
            {
                if (original == null) File.Delete(path);
                else Write(path, original);
                throw;
            }
        }
    }

    internal static async Task<int> ApplyAsync(ModShortcut key, string[] known)
    {
        var failures = await Task.Run(() =>
        {
            lock (Gate)
            {
                Load();
                int failed = 0;
                var roots = saved!.Roots.Union(known, StringComparer.OrdinalIgnoreCase);
                var installed = new List<string>();
                var ready = new List<string>();
                foreach (var root in roots)
                {
                    try
                    {
                        if (!Directory.Exists(root))
                        {
                            if (saved.Roots.Contains(root, StringComparer.OrdinalIgnoreCase)) throw new DirectoryNotFoundException(root);
                            continue;
                        }
                        if (GameMod.Installed(root) == null) continue;
                        ready.Add(root);
                        installed.Add(root);
                    }
                    catch (Exception ex)
                    {
                        installed.Add(root);
                        BetaLog.Write("检查模组目录失败", ex);
                        failed++;
                    }
                }
                Save(new(key.ToString(), installed.ToArray()));
                Current = key;
                foreach (var root in ready)
                {
                    try
                    {
                        Write(Config(root), key.ToString());
                    }
                    catch (Exception ex)
                    {
                        BetaLog.Write("同步模组快捷键失败", ex);
                        failed++;
                    }
                }
                return failed;
            }
        });
        Changed?.Invoke();
        return failures;
    }
}
