namespace KairosoftGameToolbox.Services;

public static class WindowLayout
{
    public const int MinimumWindowWidth = 1280;
    public const int MinimumWindowHeight = 720;
    public const double MinimumContentScale = 0.9;

    public static (int Width, int Height) MinimumSize(int workWidth, int workHeight)
    {
        if (workWidth <= 0 || workHeight <= 0) throw new ArgumentOutOfRangeException(nameof(workWidth));
        return (Math.Min(MinimumWindowWidth, workWidth), Math.Min(MinimumWindowHeight, workHeight));
    }

    // Logical XAML units: keep text readable and let the existing layouts reflow below the baseline.
    public static (double Width, double Height, double Scale) Fit(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            return (0, 0, 1);
        var scale = Math.Clamp(Math.Min(width / 1100, height / 700), MinimumContentScale, 1);
        return (width / scale, height / scale, scale);
    }
}
