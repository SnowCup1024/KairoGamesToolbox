using System.Diagnostics;

namespace KairoMods;

// A monotonic clock available in both the Unity Mono and IL2CPP runtimes.
internal static class MenuClock
{
    public static long Milliseconds => (long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency));
}
