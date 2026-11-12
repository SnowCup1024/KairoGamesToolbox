using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KairoMods.Protocol;

namespace KairosoftGameToolbox.Services;

public static class ModControlClient
{
    public static Task<ModControlResponse> SendFeaturesAsync(uint appId, string directory,
        Dictionary<string, FeatureState>? features = null, CancellationToken cancellationToken = default)
        => SendFeaturesAsync(BundledModService.ForGame(appId) ?? throw new InvalidDataException("Unknown game."),
            directory, features, cancellationToken);

    public static Task<ModControlResponse> SendFeaturesAsync(GameModDefinition definition, string directory,
        Dictionary<string, FeatureState>? features = null, CancellationToken cancellationToken = default)
    {
        if (features != null) ControlProtocol.ValidateState(definition.Rules, features);
        return ExchangeAsync(definition, directory,
            new(ControlProtocol.Version, features == null ? "status" : "set", features,
                RequestId: Guid.NewGuid().ToString("N")), cancellationToken);
    }

    public static Task<ModControlResponse> ExecuteAsync(GameModDefinition definition, string directory,
        string featureId, string session, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(session) || !definition.Rules.TryGetValue(featureId, out var rule)
            || rule.Kind != FeatureKind.Action) throw new InvalidDataException("Invalid action.");
        // 一次性操作不自动重试，避免确认丢失后重复执行。
        return ExchangeAsync(definition, directory,
            new(ControlProtocol.Version, "execute", FeatureId: featureId, Session: session,
                RequestId: Guid.NewGuid().ToString("N")), cancellationToken);
    }

    private static async Task<ModControlResponse> ExchangeAsync(GameModDefinition definition, string directory,
        ModControlRequest request, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(request);
        if (bytes.Length >= ControlProtocol.MaxMessageBytes) throw new InvalidDataException("Request too large.");
        using var pipe = new NamedPipeClientStream(".", PipeName(definition.AppId, directory), PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(deadline.Token);
        await pipe.WriteAsync(bytes, deadline.Token);
        await pipe.WriteAsync(new byte[] { 10 }, deadline.Token);
        await pipe.FlushAsync(deadline.Token);
        var response = new List<byte>();
        var one = new byte[1];
        while (response.Count < ControlProtocol.MaxMessageBytes)
        {
            if (await pipe.ReadAsync(one, deadline.Token) == 0) throw new IOException(L.T("模组连接已断开。"));
            if (one[0] == 10) break;
            response.Add(one[0]);
        }
        if (response.Count == ControlProtocol.MaxMessageBytes) throw new InvalidDataException(L.T("模组响应过长。"));
        var reply = JsonSerializer.Deserialize<ModControlResponse>(response.ToArray())
            ?? throw new InvalidDataException(L.T("模组响应无效。"));
        if (reply.Protocol != ControlProtocol.Version || reply.AppId != definition.AppId
            || string.IsNullOrWhiteSpace(reply.Session) || reply.RequestId != request.RequestId
            || (request.Session != null && reply.Session != request.Session)
            || !string.Equals(Path.GetFullPath(reply.Directory).TrimEnd('\\', '/'),
                Path.GetFullPath(directory).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T("响应来自不匹配的游戏或协议。"));
        if (reply.Features == null) throw new InvalidDataException("Missing feature state.");
        ControlProtocol.ValidateState(definition.Rules, reply.Features);
        return reply;
    }

    public static string PipeName(uint appId, string directory)
    {
        var normalized = Path.GetFullPath(directory).TrimEnd('\\', '/').ToUpperInvariant();
        return $"KairoMods.{appId}." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..24];
    }
}
