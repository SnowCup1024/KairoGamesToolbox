using BepInEx;
using BepInEx.Unity.IL2CPP;
using System.Security.Cryptography;
using System.Text;

namespace KairoMods.SkyshipQuestStory;

[BepInPlugin("snowcup.kairomods.skyshipqueststory", "KairoMods.SkyshipQuestStory", "2026.9.30")]
public sealed class GamePlugin : BasePlugin
{
    private GameControl? control;
    private GameControlServer? server;

    public override void Load()
    {
        var directory = Path.GetDirectoryName(Environment.ProcessPath)!;
        var identity = File.ReadAllLines(Path.Combine(directory, "KairoGames_Data", "app.info"));
        if (IntPtr.Size != 4 || identity.Length < 2 || identity[0].Trim() != "Kairosoft"
            || identity[1].Trim().Normalize(NormalizationForm.FormKC) != "飛空艇クエスト島")
            throw new InvalidOperationException("Skyship x86 identity mismatch.");
        foreach (var (relative, expected) in new[] {
            ("GameAssembly.dll", "EAA73D94BD8174627D1A1EBD0CD71ED4C61999A1996ABD2692C66A143DB8F527"),
            ("KairoGames_Data/il2cpp_data/Metadata/global-metadata.dat", "1C8620CCF129D732FF33100BEEFDC24A73BC35D2C99ED075F4F55C04DE119266") })
        {
            using var stream = File.OpenRead(Path.Combine(directory, relative));
            using var hash = SHA256.Create();
            if (Convert.ToHexString(hash.ComputeHash(stream)) != expected)
                throw new InvalidOperationException("Skyship fingerprint mismatch: " + relative);
        }
        control = new GameControl(Log, directory);
        server = new GameControlServer(directory);
        server.Start(error => Log.LogError("Control pipe failed | " + error.Message));
        GameUpdate.Pump = () => { control.Pump(); server.Pump(control.Handle); };
        AddComponent<GameUpdate>();
    }

    public override bool Unload()
    {
        GameUpdate.Pump = null;
        server?.Dispose();
        control?.Dispose();
        return true;
    }
}

public sealed class GameUpdate : UnityEngine.MonoBehaviour
{
    internal static Action? Pump;
    public GameUpdate(IntPtr pointer) : base(pointer) { }
    public void Update() => Pump?.Invoke();
}
