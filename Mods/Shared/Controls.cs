namespace KairoMods;

internal enum ControlKind { Switch, Factor, Amount, Action }

internal sealed class Option
{
    public readonly string Label;
    public string Hint { get; }
    public readonly ControlKind Kind;
    public readonly int Max;
    public int Value = 1;
    public bool Available = true;
    public bool Enabled => Value > 1 && Available;

    public Option(string label, string hint, ControlKind kind, int max = 100)
        => (Label, Hint, Kind, Max) = (label, hint, kind, max);
}

internal sealed record Group(string Title, params Option[] Items)
{
    public Option? DividerBefore { get; init; }
    public bool ShowZoom { get; init; }
}

internal abstract class Controls
{
    public abstract Group[] Groups { get; }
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
