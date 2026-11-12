using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using KairosoftGameToolbox.Services;
using KairoMods.Protocol;

static class ModControlChecks
{
    public static async Task RunAsync(Action<string, bool> check)
    {
        var definition = TestModFixture.Definition;
        var directory = Path.Combine(Path.GetTempPath(), "KairoPipe-" + Guid.NewGuid());
        check("管道按安装目录隔离", ModControlClient.PipeName(123, directory) != ModControlClient.PipeName(123, directory + "other"));
        var states = ModConfiguration.Defaults(definition.Rules);
        async Task Exchange(string name, Func<ModControlResponse, ModControlResponse> change, bool reject = false, bool action = false)
        {
            using var server = new NamedPipeServerStream(ModControlClient.PipeName(123, directory),
                PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var serving = Task.Run(async () =>
            {
                await server.WaitForConnectionAsync(timeout.Token);
                using var reader = new StreamReader(server, Encoding.UTF8, false, 1024, true);
                var request = JsonSerializer.Deserialize<ModControlRequest>((await reader.ReadLineAsync(timeout.Token))!)!;
                if (action && (request.Action != "execute" || request.FeatureId != "action" || request.Session != "session" || request.Features != null))
                    throw new Exception("Action was serialized as settings.");
                var reply = change(new(ControlProtocol.Version, 123, directory, "session", true, states, RequestId: request.RequestId));
                await server.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(reply) + "\n"), timeout.Token);
                await server.FlushAsync(timeout.Token);
            });
            try
            {
                var reply = action ? await ModControlClient.ExecuteAsync(definition, directory, "action", "session", timeout.Token)
                    : await ModControlClient.SendFeaturesAsync(definition, directory, states, timeout.Token);
                check(name, !reject && reply.Ready);
            }
            catch (InvalidDataException) when (reject) { check(name, true); }
            await serving;
        }
        await Exchange("协议3设置往返", r => r);
        await Exchange("一次性操作独立发送", r => r, action: true);
        await Exchange("拒绝旧协议", r => r with { Protocol = 2 }, true);
        await Exchange("拒绝其他游戏", r => r with { AppId = 456 }, true);
        await Exchange("拒绝其他目录", r => r with { Directory = directory + "other" }, true);
        await Exchange("拒绝缺失会话", r => r with { Session = "" }, true);
        await Exchange("拒绝错误请求确认", r => r with { RequestId = "other" }, true);
        await Exchange("动作拒绝切换会话", r => r with { Session = "other" }, true, true);
        await Exchange("拒绝越界参数", r => r with { Features = new(states) { ["choice"] = new(true, 50) } }, true);
        using var cancel = new CancellationTokenSource(100);
        try { await ModControlClient.SendFeaturesAsync(definition, directory, cancellationToken: cancel.Token); check("离线可取消", false); }
        catch (OperationCanceledException) { check("离线可取消", true); }
    }
}
