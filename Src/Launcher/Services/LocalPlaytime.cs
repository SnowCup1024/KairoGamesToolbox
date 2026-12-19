using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Games;
using Microsoft.UI.Dispatching;

namespace KairosoftGameToolbox.Services;

public record PlaySource(string? Directory, double? Seconds, double? Recent, DateTimeOffset? Last, string? Alias = null);

public sealed class LocalPlaytime : IDisposable
{
    private sealed record Session(string Directory, DateTimeOffset Start, long Ticks, DateTimeOffset Launched);
    private sealed record Active(uint Id, Process Process, int Index, long Origin);
    private readonly Dictionary<uint, List<Session>> history = [];
    private readonly List<Active> active = [];
    private readonly Dictionary<uint, long> saveAt = [];
    private static readonly long SaveInterval = TimeSpan.FromMinutes(2).Ticks;
    private readonly HashSet<uint> dirty = [];
    private readonly HashSet<uint> damaged = [];
    private readonly Lock writer = new();
    private readonly Dictionary<uint, (long Minute, PlaySource[] Rows)> totals = [];
    private readonly Lock gate = new();
    private readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    private readonly Timer timer;
    private bool disposed;
    private bool warned;
    public event Action<bool>? Updated;
    public event Action<string>? Warning;
    private static string FileFor(uint id) => Path.Combine(AppPaths.Root, "Data", "Playtime", $"{id}.json");

    public LocalPlaytime() => timer = new Timer(_ => Sample());

    [DllImport("kernel32.dll")]
    private static extern bool QueryUnbiasedInterruptTime(out long ticks);

    // 只从本地启动入口接管进程句柄，绝不从运行状态快照推断计时来源。
    public void Track(LocalInstall copy, Process process)
    {
        lock (gate)
        {
            var sessions = Load(copy.AppId);
            if (disposed || damaged.Contains(copy.AppId) || !QueryUnbiasedInterruptTime(out var origin) ||
                active.Any(a => !a.Process.HasExited && string.Equals(history[a.Id][a.Index].Directory,
                    copy.Directory, StringComparison.OrdinalIgnoreCase)))
            {
                process.Dispose();
                return;
            }
            var now = DateTimeOffset.UtcNow;
            totals.Remove(copy.AppId);
            sessions.Add(new(copy.Directory, now, 0, now));
            saveAt.TryAdd(copy.AppId, origin + SaveInterval);
            active.Add(new(copy.AppId, process, sessions.Count - 1, origin));
            process.Exited += (_, _) => ThreadPool.QueueUserWorkItem(_ => Sample());
            if (active.Count == 1) timer.Change(2000, 2000);
            process.EnableRaisingEvents = true;
        }
    }

    private List<Session> Load(uint id)
    {
        if (history.TryGetValue(id, out var saved)) return saved;
        try
        {
            var path = FileFor(id);
            var rows = JsonSerializer.Deserialize<List<Session>>(File.ReadAllText(path));
            if (rows == null || rows.Any(s => s == null || !Path.IsPathFullyQualified(s.Directory) ||
                s.Ticks < 0 || s.Start == default)) throw new InvalidDataException();
            return history[id] = rows;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return history[id] = [];
        }
        catch (Exception ex)
        {
            damaged.Add(id);
            Report("无法读取本地游戏时间，已保留原文件。", ex);
            return history[id] = [];
        }
    }

    public PlaySource[] Sources(uint id)
    {
        lock (gate)
        {
            var minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
            if (totals.TryGetValue(id, out var cached) && cached.Minute == minute) return cached.Rows;
            var cutoff = DateTimeOffset.UtcNow.AddDays(-14);
            var rows = Load(id).GroupBy(s => s.Directory, StringComparer.OrdinalIgnoreCase)
                .Select(g => new PlaySource(g.Key, g.Sum(s => TimeSpan.FromTicks(s.Ticks).TotalSeconds),
                    g.Sum(s => Math.Max(0, TimeSpan.FromTicks(s.Ticks).TotalSeconds -
                        Math.Max(0, (cutoff - s.Start).TotalSeconds))), g.Max(s => s.Launched))).ToArray();
            totals[id] = (minute, rows);
            return rows;
        }
    }

    private void Sample(bool flush = false)
    {
        lock (writer)
        {
            if (disposed) return;
            try
            {
                if (!QueryUnbiasedInterruptTime(out var now)) return;
                List<(uint Id, Session[] Rows)> pending = [];
                lock (gate)
                {
                    var changed = active.Count > 0;
                    var refreshLibrary = false;
                    foreach (var a in active.ToArray())
                    {
                        totals.Remove(a.Id);
                        var rows = history[a.Id];
                        var row = rows[a.Index];
                        var elapsed = now - a.Origin;
                        refreshLibrary |= row.Ticks == 0 || elapsed / TimeSpan.TicksPerMinute != row.Ticks / TimeSpan.TicksPerMinute;
                        if (a.Process.HasExited)
                        {
                            refreshLibrary = true;
                            elapsed -= Math.Max(0, (DateTime.UtcNow - a.Process.ExitTime.ToUniversalTime()).Ticks);
                            saveAt[a.Id] = 0;
                            active.Remove(a);
                            a.Process.Dispose();
                        }
                        // 休眠或系统时间跳变后另起时间段，近两周窗口按实际游玩区间裁切。
                        else if (Math.Abs((DateTimeOffset.UtcNow - row.Start).Ticks - elapsed) > 5 * TimeSpan.TicksPerSecond)
                        {
                            var delta = Math.Max(0, elapsed - row.Ticks);
                            active.Remove(a);
                            active.Add(a with { Index = rows.Count, Origin = now - delta });
                            rows.Add(new(row.Directory, DateTimeOffset.UtcNow.AddTicks(-delta), delta, row.Launched));
                            dirty.Add(a.Id);
                            continue;
                        }
                        rows[a.Index] = row with { Ticks = Math.Max(row.Ticks, elapsed) };
                        dirty.Add(a.Id);
                    }
                    foreach (var id in dirty.ToArray())
                        if (flush || now >= saveAt[id]) pending.Add((id, history[id].ToArray()));
                    if (changed) queue.TryEnqueue(() => { if (!disposed) Updated?.Invoke(refreshLibrary); });
                }
                foreach (var (id, snapshot) in pending)
                {
                    try
                    {
                        var path = FileFor(id);
                        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        try
                        {
                            File.WriteAllText(temp, JsonSerializer.Serialize(snapshot));
                            File.Move(temp, path, true);
                            dirty.Remove(id);
                            lock (gate)
                            {
                                if (active.Any(a => a.Id == id)) saveAt[id] = now + SaveInterval;
                                else saveAt.Remove(id);
                            }
                        }
                        finally { File.Delete(temp); }
                    }
                    catch (Exception e) { Report("本地游戏时间保存失败，将自动重试。", e); }
                }
                lock (gate)
                    if (active.Count == 0 && dirty.Count == 0) timer.Change(Timeout.Infinite, Timeout.Infinite);
            }
            catch (Exception e) { Report("本地游戏计时异常。", e); }
        }
    }

    private void Report(string message, Exception e)
    {
        if (warned) return;
        warned = true;
        BetaLog.Write(message, e);
        queue.TryEnqueue(() => Warning?.Invoke(message));
    }

    public void Dispose()
    {
        lock (writer)
        lock (gate)
        {
            if (disposed) return;
            Sample(flush: true);
            disposed = true;
            timer.Dispose();
            foreach (var a in active) a.Process.Dispose();
        }
    }
}
