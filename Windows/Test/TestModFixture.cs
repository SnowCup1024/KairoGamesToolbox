using System.Security.Cryptography;
using System.Text;
using KairoMods.Protocol;
using KairosoftGameToolbox.Services;

static class TestModFixture
{
    public static Dictionary<string, string> Text(string value) => new() { ["zh-CN"] = value, ["zh-TW"] = value, ["en"] = value, ["ja"] = value };
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static GameModDefinition Definition => new(123, "Fixture", "2026-11-11", false,
        new("fixture", "https://example.com/runtime.zip", Hash("runtime")),
        new() { new("GameAssembly.dll", Hash("code")) },
        new() { new("BepInEx/plugins/test.dll", Hash("plugin")) },
        new() {
            new("moneyReverse", Text("金钱"), Text("数值功能"), Text("金钱"), new(FeatureKind.Number, 1, -10, 200, 0.5m, PreviousIds: new[] { "oldMoney" })),
            new("toggle", Text("开关"), Text("布尔功能")),
            new("choice", Text("选项"), Text("选项功能"), Parameter: new(FeatureKind.Choice, 2, Choices: new decimal[] { 2, 7, 125 })),
            new("action", Text("执行"), Text("一次性操作"), Parameter: new(FeatureKind.Action, Persist: false))
        }, new() { ["zh-CN"] = "{0} {1}{2} {3}", ["zh-CN.increase"] = "增加", ["zh-CN.decrease"] = "减少" });
}
