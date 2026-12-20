namespace KairosoftGameToolbox.Core.Settings;

public sealed record ModShortcut(bool Ctrl, bool Alt, bool Shift, int Function)
{
    public const string FileName = "KairoMods.shortcut";
    public override string ToString() =>
        (Ctrl ? "Ctrl + " : "") + (Alt ? "Alt + " : "") + (Shift ? "Shift + " : "") + $"F{Function}";

    public static ModShortcut Parse(string text)
    {
        var value = text.Trim();
        if (int.TryParse(value[(value.LastIndexOf('F') + 1)..], out int number) && number is >= 1 and <= 12)
        {
            var key = new ModShortcut(value.Contains("Ctrl"), value.Contains("Alt"), value.Contains("Shift"), number);
            if (value == key.ToString()) return key;
        }
        throw new InvalidDataException("模组快捷键格式错误，请在工具箱中重新保存。");
    }
}
