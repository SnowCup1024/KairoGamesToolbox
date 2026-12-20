namespace KairoMods;

internal enum ControlKind { Switch, Factor, Amount, Action }

internal sealed class Option
{
    public readonly string Label;
    public string Hint { get; }
    public readonly ControlKind Kind;
    private readonly int fullMax;
    public int Max { get; private set; }
    public int NormalMax { get; init; } = 1;
    public void SetLimits(bool cheats)
    {
        Max = cheats ? fullMax : NormalMax;
        Value = Math.Min(Value, Max);
    }
    public int Value = 1;
    public bool Available = true;
    public bool Enabled => Value > 1 && Available;

    public Option(string label, string hint, ControlKind kind, int max = 100)
        => (Label, Hint, Kind, fullMax) = (label, hint, kind, max);
}

internal sealed record Group(string Title, params Option[] Items)
{
    public Option? DividerBefore { get; init; }
    public bool ShowZoom { get; init; }
}

internal abstract class Controls
{
    public abstract Group[] Groups { get; }
    public abstract Group Normal { get; }
    private enum Mode { Normal, Protected, AllowSteam }
    private volatile Mode mode;
    public bool Cheats => mode != Mode.Normal;
    public bool AllowSteam => mode == Mode.AllowSteam;
    protected bool BlockSteam => mode == Mode.Protected;
    protected abstract bool EnsureSteamGuard();

    public bool GuardFailed { get; private set; }

    public void SetCheats(bool enabled)
    {
        if (enabled)
        {
            mode = Mode.Protected;
            GuardFailed = !EnsureSteamGuard();
        }
        foreach (var option in Items) option.SetLimits(enabled);
        if (!enabled) mode = Mode.Normal;
    }

    public void SetSteam(bool allowed)
    {
        if (Cheats) mode = allowed ? Mode.AllowSteam : Mode.Protected;
    }
    public IEnumerable<Option> Items => Groups.SelectMany(g => g.Items);
    public bool Ready { get; protected set; }
    public string Status { get; protected set; } = "进入经营画面后可用";
    public long Balance { get; protected set; }
    public long Limit { get; protected set; }
    public int Session { get; protected set; }
    public virtual void Prepare() { }
    public abstract void Refresh();
    public abstract string Preview(Option action);
    public abstract string Execute(Option action, long? amount);

    public void Reset()
    {
        foreach (var item in Items) item.Value = 1;
    }
}
