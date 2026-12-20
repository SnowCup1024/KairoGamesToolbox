using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using KairosoftGameToolbox.Core;

namespace KairosoftGameToolbox.Services;

internal sealed class InstanceSwitch : IDisposable
{
    private static readonly string PipeName = $"KairoGamesToolbox.{Process.GetCurrentProcess().SessionId}";
    private readonly CancellationTokenSource stop = new();

    public async Task ListenAsync(Action exit, Action<LocalShortcut> launch)
    {
        var token = stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(90));
                using var writer = new StreamWriter(server) { AutoFlush = true };
                using var reader = new StreamReader(server);
                await writer.WriteLineAsync($"{Environment.ProcessId} {ProductVersion.Internal}");
                var command = await reader.ReadLineAsync(deadline.Token);
                if (command == "exit") exit();
                else if (LocalShortcut.Parse(command) is { } shortcut) launch(shortcut);
            }
            catch (OperationCanceledException) { }
            catch (IOException) when (!token.IsCancellationRequested) { await Task.Delay(150); }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested) BetaLog.Write("接收实例请求失败", error);
                return;
            }
        }
    }

    public static EventWaitHandle? Acquire()
    {
        const string name = @"Local\KairoGamesToolbox.Activate";
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var first);
        if (first) return signal;
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            using var running = ReadOwner(pipe);
            if (running == null) throw new IOException();
            var (process, version) = (running.Process, running.Version);
            var target = Version.Parse(ProductVersion.Internal);
            if (target == version && LocalShortcut.Requested is { } shortcut)
            {
                using var writer = new StreamWriter(pipe) { AutoFlush = true };
                writer.WriteLine(shortcut.Command);
                return null;
            }
            if (target == version || (target < version && MessageBoxW(0,
                $"正在运行 {version}，即将打开较旧的 {target}。是否退出当前版本并切换？",
                "切换工具箱版本", 0x124) != 6))
            {
                signal.Set();
                return null;
            }
            using (var writer = new StreamWriter(pipe) { AutoFlush = true })
                writer.WriteLine("exit");
            if (!process.WaitForExit(10000)) throw new TimeoutException();
            signal.Dispose();
            var next = new EventWaitHandle(false, EventResetMode.AutoReset, name, out first);
            if (first) return next;
            next.Set();
            next.Dispose();
        }
        catch (Exception error)
        {
            if (!signal.SafeWaitHandle.IsClosed) signal.Set();
            BetaLog.Write("切换工具箱版本失败", error);
            MessageBoxW(0, "无法确认或正常退出正在运行的工具箱。请从托盘菜单退出后重新打开目标版本。",
                "无法切换版本", 0x30);
        }
        finally { signal.Dispose(); }
        return null;
    }

    private sealed record Owner(Process Process, Version Version) : IDisposable
    {
        public void Dispose() => Process.Dispose();
    }

    private static Owner? ReadOwner(Stream pipe)
    {
        using var reader = new StreamReader(pipe, leaveOpen: true);
        var line = reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        return line?.Split(' ') is [var pid, var version] && Version.TryParse(version, out var number)
            ? new(Process.GetProcessById(int.Parse(pid)), number) : null;
    }

    public void Dispose() { stop.Cancel(); stop.Dispose(); }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint owner, string text, string title, uint flags);
}
