using System.Reflection;

namespace KairosoftGameToolbox.Core;

public static class ProductVersion
{
    private static readonly Assembly Source = typeof(ProductVersion).Assembly;
    private static readonly Version FileNumber = Version.Parse(
        Source.GetCustomAttribute<AssemblyFileVersionAttribute>()!.Version);
    public static bool IsBeta { get; } = bool.Parse(Source.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "ToolboxIsBeta").Value!);
    public static string Internal => FileNumber.ToString(3);
    public static string Display => IsBeta
        ? $"v{FileNumber.ToString(2)} Beta {FileNumber.Build}.{FileNumber.Revision}"
        : $"v{FileNumber.ToString(2)} Release";
}
