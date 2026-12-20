using System.ComponentModel;
using KairosoftGameToolbox.Core.Games;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KairosoftGameToolbox.Core;
using Microsoft.UI.Xaml;
using Microsoft.Win32.SafeHandles;

namespace KairosoftGameToolbox.Services;

public sealed class GameRuntime : IDisposable
{
    private record Instance(int Pid, long Started, string File);
    private sealed record Request(long Deadline, int? Pid, HashSet<int> Existing);
    private readonly Dictionary<string, Request> pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Instance> launched = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SemaphoreSlim gate = new(1);
    private List<Instance> running = [];
    private bool disposed;
    private readonly Dictionary<Instance, Process> watched = [];
    private readonly Microsoft.UI.Dispatching.DispatcherQueue queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();

    private void WatchExit(Instance game)
    {
        Process? process = null;
        try
        {
            process = Process.GetProcessById(game.Pid);
            if (process.StartTime.Ticks != game.Started) return;
            process.Exited += (_, _) => queue.TryEnqueue(async () => await RefreshAsync());
            process.EnableRaisingEvents = true;
            watched.Add(game, process);
            process = null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // 无法订阅时继续用进程快照确认退出。
        }
        finally { process?.Dispose(); }
    }

    internal event Action? Observed;
    public event Action? Changed;
    public event Action<bool>? Playing;
    public event Action<string>? Warning;

    public GameRuntime() => timer.Tick += async (_, _) => await RefreshAsync();

    public string? Status(string directory)
    {
        if (pending.Keys.Any(file => Same(Path.GetDirectoryName(file)!, directory))) return "启动中";
        return running.Any(p => Same(Path.GetDirectoryName(p.File)!, directory)) ? "运行中" : null;
    }

    private static bool Same(string a, string b) => StringComparer.OrdinalIgnoreCase.Equals(a, b);

    public async Task StartAsync(string file, Func<Task<int?>> start)
    {
        await gate.WaitAsync();
        try
        {
            if (disposed || pending.ContainsKey(file)) return;
            var before = await Task.Run(ReadProcesses);
            if (disposed) return;
            Apply(before);
            if (running.Any(p => Same(p.File, file))) return;

            // Steam 只返回协议处理结果，不能把 Steam 客户端当成游戏进程。
            var request = new Request(Environment.TickCount64 + 90000, null, before.Ids);
            pending.Add(file, request);
            Changed?.Invoke();
            try
            {
                var pid = await start();
                pending[file] = request with { Pid = pid };
                timer.Interval = TimeSpan.FromSeconds(1);
                if (!disposed) timer.Start();
            }
            catch
            {
                pending.Remove(file);
                Changed?.Invoke();
                throw;
            }
        }
        finally { gate.Release(); }
    }

    public async Task RefreshAsync(bool idleProbe = false)
    {
        if (disposed || !gate.Wait(0)) return;
        try
        {
            if (idleProbe && timer.IsEnabled) return;
            if (!idleProbe && Changed == null && pending.Count == 0 && launched.Count == 0)
            {
                timer.Stop();
                return;
            }
            if (!idleProbe) timer.Start();
            var snapshot = await Task.Run(ReadProcesses);
            if (!disposed) Apply(snapshot);
        }
        catch (Exception ex) { BetaLog.Write("读取游戏运行状态失败", ex); }
        finally { gate.Release(); }
    }

    private void Apply((List<Instance> Games, HashSet<int> Ids) snapshot)
    {
        foreach (var old in running)
            if (snapshot.Ids.Contains(old.Pid) && !snapshot.Games.Any(p => p.Pid == old.Pid))
                snapshot.Games.Add(old);
        running = snapshot.Games;
        Observed?.Invoke();
        var wasPlaying = launched.Count > 0;
        // 暂时无法读取进程路径时保留已跟踪的实例，不能据此判断游戏退出。
        launched.RemoveWhere(old => !snapshot.Ids.Contains(old.Pid) ||
            running.Any(p => p.Pid == old.Pid && p.Started != old.Started));
        foreach (var (file, request) in pending.ToArray())
        {
            var match = running.Find(p => Same(p.File, file) &&
                (request.Pid is int id ? p.Pid == id : !request.Existing.Contains(p.Pid)));
            if (match != null)
            {
                pending.Remove(file);
                if (launched.Add(match)) WatchExit(match);
            }
            else if (Environment.TickCount64 >= request.Deadline ||
                     request.Pid is int pid && !snapshot.Ids.Contains(pid))
            {
                pending.Remove(file);
                Warning?.Invoke("未检测到游戏启动，请检查游戏或 Steam 客户端。");
            }
        }
        foreach (var game in watched.Keys.Where(g => !launched.Contains(g)).ToArray())
        {
            watched[game].Dispose();
            watched.Remove(game);
        }
        timer.Interval = TimeSpan.FromSeconds(pending.Count > 0 ? 1 : launched.Count > 0 && watched.Count == launched.Count ? 5 : 2);
        if (wasPlaying != (launched.Count > 0)) Playing?.Invoke(launched.Count > 0);
        Changed?.Invoke();
    }

    private string[] names = ["KairoGames", "OPGG"];
    public void SetEntries(IEnumerable<LocalInstall> copies) =>
        names = copies.Select(c => Path.GetFileNameWithoutExtension(c.Executable()))
            .Append("KairoGames").Append("OPGG").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    // 只查询同一 Windows 会话下的同名进程，使用受限查询权限读取完整路径。
    private (List<Instance> Games, HashSet<int> Ids) ReadProcesses()
    {
        using var current = Process.GetCurrentProcess();
        var session = current.SessionId;
        List<Instance> games = [];
        HashSet<int> ids = [];
        foreach (var name in names.Concat(launched.Select(p => Path.GetFileNameWithoutExtension(p.File)))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    if (process.SessionId != session) continue;
                    ids.Add(process.Id);
                    using var handle = OpenProcess(0x1000, false, process.Id);
                    if (handle.IsInvalid) continue;
                    var size = 32768;
                    var path = new StringBuilder(size);
                    if (QueryFullProcessImageName(handle, 0, path, ref size))
                        games.Add(new(process.Id, process.StartTime.Ticks, path.ToString()));
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        return (games, ids);
    }

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);

    public void Dispose()
    {
        disposed = true;
        foreach (var process in watched.Values) process.Dispose();
        watched.Clear();
        timer.Stop();
    }
}
