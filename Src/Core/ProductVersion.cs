using System.Reflection;

namespace KairosoftGameToolbox.Core;

public static class ProductVersion
{
    public static string Display { get; } = ReadDisplay();

    private static string ReadDisplay()
    {
        var assembly = typeof(ProductVersion).Assembly;
        var v = assembly.GetName().Version!;
        var beta = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "ToolboxIsBeta").Value;
        return $"v{v.Major}.{v.Minor} " + (bool.Parse(beta!) ? $"Beta {v.Build}" : "Release");
    }
}
