using System.Text.Json;
using KairoMods.Protocol;
using KairosoftGameToolbox.Services;

static class ModFeatureChecks
{
    public static void Run(Action<string, bool> check)
    {
        check("无内置模组及插件资源", BundledModService.Definitions.Count == 0
            && !typeof(BundledModService).Assembly.GetManifestResourceNames().Any(n => n.StartsWith("ModPayload.")));
        check("无模组时不提供控制项和连接", ModFeatures.ForGame(123).Count == 0 && !ModFeatures.CanConnect(123, null));
        var definition = TestModFixture.Definition;
        BundledModService.ValidateDefinition(definition);
        var rules = definition.Rules;
        var states = ModConfiguration.Defaults(rules);
        check("一次性操作不进入设置", !states.ContainsKey("action") && states.Count == 3);
        check("数值支持小数及按定义约束", rules["moneyReverse"].Accepts(new(true, 2.5m))
            && !rules["moneyReverse"].Accepts(new(true, 2.1m)) && !rules["moneyReverse"].Accepts(new(true, 201)));
        check("选项由定义决定", rules["choice"].Accepts(new(true, 7)) && !rules["choice"].Accepts(new(true, 50)));
        var wideRange = new FeatureRule(FeatureKind.Number, -1, -1, decimal.MaxValue, decimal.MaxValue);
        wideRange.Validate();
        check("大范围步长校验不溢出", wideRange.Accepts(new(true, decimal.MaxValue - 1))
            && !wideRange.Accepts(new(true, decimal.MaxValue)));
        var root = Path.Combine(Path.GetTempPath(), "KairoFeature-" + Guid.NewGuid().ToString("N"));
        try
        {
            states["moneyReverse"] = new(true, 2.5m);
            ModConfiguration.Save(root, definition.AppId, rules, states);
            var loaded = ModConfiguration.Load(root, definition.AppId, rules, out var warning);
            check("配置往返保留小数", warning == null && loaded["moneyReverse"] == states["moneyReverse"]);
            var path = ModConfiguration.FilePath(root, definition.AppId);
            File.WriteAllText(path, JsonSerializer.Serialize(new { Schema = 1, AppId = definition.AppId,
                Features = new { oldMoney = new { Enabled = true, Multiplier = 7 } } }));
            loaded = ModConfiguration.Load(root, definition.AppId, rules, out warning);
            check("旧倍率配置及功能改名迁移", warning == null && loaded["moneyReverse"] == new FeatureState(true, 7)
                && loaded["choice"] == rules["choice"].DefaultState && !loaded.ContainsKey("action"));
            File.WriteAllText(path, JsonSerializer.Serialize(new { Schema = 2, AppId = definition.AppId,
                Features = new { moneyReverse = new { Enabled = true, Value = 999 } } }));
            loaded = ModConfiguration.Load(root, definition.AppId, rules, out warning);
            check("超出新范围明确回退", warning != null && loaded["moneyReverse"] == rules["moneyReverse"].DefaultState);
            var before = File.ReadAllText(path);
            try { ModConfiguration.Save(root, definition.AppId, rules, new(states) { ["choice"] = new(true, 50) }); check("非法配置拒绝写入", false); }
            catch (InvalidDataException) { check("非法配置保留原文件", File.ReadAllText(path) == before); }
            File.WriteAllText(path, "{");
            loaded = ModConfiguration.Load(root, definition.AppId, rules, out warning);
            check("损坏配置回退并报告", warning != null && loaded.Values.All(s => !s.Enabled));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
