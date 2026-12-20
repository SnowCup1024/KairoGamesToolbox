using KairosoftGameToolbox.Core.Games;
using System.Security.Cryptography;
using System.Text;

namespace KairosoftGameToolbox.Services;

internal sealed record LocalShortcut(uint Id, string Key)
{
    public static LocalShortcut? Requested => Environment.GetCommandLineArgs() is [_, "--local", var command]
        ? Parse(command) : null;

    public static LocalShortcut? Parse(string? command) =>
        command?.Split(':') is [var id, { Length: 64 } key] && uint.TryParse(id, out var app)
        && key.All(char.IsAsciiHexDigit) ? new(app, key) : null;

    public string Command => $"{Id}:{Key}";

    public static LocalShortcut For(LocalInstall copy) => new(copy.AppId,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(copy.Directory.ToUpperInvariant()))));

    public static void Create(LocalInstall copy, string title)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!Directory.Exists(desktop)) throw new DirectoryNotFoundException();
        var name = string.Concat(title.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        if (name.Length == 0) name = $"AppID {copy.AppId}";
        var file = Path.Combine(desktop, name + ".lnk");
        for (int i = 2; File.Exists(file); i++)
            file = Path.Combine(desktop, $"{name} ({i}).lnk");

        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        dynamic link = shell.CreateShortcut(file);
        link.TargetPath = Environment.ProcessPath!;
        link.Arguments = "--local " + For(copy).Command;
        link.IconLocation = Path.Combine(copy.Directory, "KairoGames.exe") + ",0";
        link.Description = copy.Directory;
        link.Save();
    }
}
