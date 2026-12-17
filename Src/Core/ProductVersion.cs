namespace KairosoftGameToolbox.Core;

public static class ProductVersion
{
    private static readonly Version FileNumber = typeof(ProductVersion).Assembly.GetName().Version!;
    public static bool IsBeta => FileNumber.Revision > 0;
    public static string Internal => FileNumber.ToString(4);
    public static string Display => IsBeta
        ? $"v{FileNumber.ToString(2)} Beta {FileNumber.Build}.{FileNumber.Revision}"
        : $"v{FileNumber.ToString(2)} Release";
}
