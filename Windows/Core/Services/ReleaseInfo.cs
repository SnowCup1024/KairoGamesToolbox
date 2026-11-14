namespace KairosoftGameToolbox.Services;

public static class ReleaseInfo
{
    public static string Version { get; } = typeof(ReleaseInfo).Assembly.GetName().Version!.ToString(3);
    public static bool IsBeta { get; } = typeof(ReleaseInfo).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(a => a.Key == "ToolboxIsBeta").Value == "true";
    private static readonly Lazy<string> changelog = new(ReadChangelog);
    public static string Changelog => changelog.Value;

    private static string ReadChangelog()
    {
        using var stream = typeof(ReleaseInfo).Assembly.GetManifestResourceStream("CHANGELOG.md")
            ?? throw new InvalidDataException("Bundled CHANGELOG.md is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string DisplayVersion => FormatDisplay(Version, IsBeta);

    public static string FormatDisplay(string version, bool beta)
    {
        var number = System.Version.Parse(version);
        if (number.Build < 1 || number.Revision >= 0) throw new ArgumentException("Version must contain three parts and z must be positive.", nameof(version));
        return $"v{number.Major}.{number.Minor}" + (beta ? $" Beta {number.Build}" : " Release");
    }
}
