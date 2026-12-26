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
    private volatile bool blockSteam;
    public bool Cheats { get; private set; }
    public bool BlockSteam => blockSteam;
    public Func<bool, bool>? SaveSteamChoice { get; set; }
    public bool SaveFailed { get; private set; }
    protected abstract bool EnsureSteamGuard();
    public bool GuardFailed { get; private set; }

    public void SetCheats(bool enabled)
    {
        foreach (var option in Items) option.SetLimits(enabled);
        Cheats = enabled;
    }

    public void SetSteamBlocked(bool blocked)
    {
        blockSteam = blocked;
        GuardFailed = blocked && !EnsureSteamGuard();
        SaveFailed = SaveSteamChoice?.Invoke(blocked) == false;
    }

    public IEnumerable<Option> Items => Groups.SelectMany(g => g.Items);
    public bool Ready { get; protected set; }
    public string Status { get; protected set; } = "进入经营画面后可用";
    public long Balance { get; protected set; }
    public long Limit { get; protected set; }
    public int Session { get; protected set; }
    public virtual void Prepare() { }
    public abstract void Refresh();
    public virtual long Current(Option option) => Balance;
    public virtual long Maximum(Option option) => Limit;
    public abstract string Preview(Option action);
    public abstract string Execute(Option action, long? amount);

    public void Reset()
    {
        foreach (var item in Items) item.Value = 1;
    }
}
