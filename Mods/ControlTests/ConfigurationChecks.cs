using System.Text.Json;
using KairoMods.Protocol;
using KairosoftGameToolbox.Services;

static class ConfigurationChecks
{
    public static void Run(Action<string, bool> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "KairoConfig-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (var definition in BundledModService.Definitions)
            {
                var ids = definition.Features.Select(f => f.Id).ToArray();
                var first = ids[0];
                var defaults = ModConfiguration.Load(root, definition.AppId, ids, out var error);
                check($"{definition.AppId} 首次全关且倍率1", error == null && defaults.Values.All(f => f == new FeatureState()));
                var desired = new Dictionary<string, FeatureState>(defaults) { [first] = new(true, 50), [ids[1]] = new(true, 0) };
                ModConfiguration.Save(root, definition.AppId, ids, desired);
                var loaded = ModConfiguration.Load(root, definition.AppId, ids, out error);
                check("保存后独立加载开关及0和50倍率", error == null && desired.All(p => loaded[p.Key] == p.Value));
                loaded[first] = new(false, 1);
                check("未保存调整不改变下次加载", ModConfiguration.Load(root, definition.AppId, ids, out _)[first] == desired[first]);
                check("不同安装目录隔离", ModConfiguration.Load(root + "-other", definition.AppId, ids, out _).Values.All(f => !f.Enabled));
                check("新增功能全关、删除功能忽略", ModConfiguration.Load(root, definition.AppId, new[] { first, "newFeature" }, out _)
                    .OrderBy(p => p.Key).SequenceEqual(new Dictionary<string, FeatureState> { [first] = desired[first], ["newFeature"] = new() }.OrderBy(p => p.Key)));
                var path = ModConfiguration.FilePath(root, definition.AppId);
                var previous = File.ReadAllText(path);
                bool rejected = false;
                try { ModConfiguration.Save(root, definition.AppId, ids, new(desired) { [first] = new(true, 2) }); }
                catch (InvalidDataException) { rejected = true; }
                check("拒绝非法倍率并保留已有配置", rejected && File.ReadAllText(path) == previous);
                rejected = false;
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { ModConfiguration.Save(root, definition.AppId, ids, defaults); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { rejected = true; }
                }
                check("替换失败保留旧配置且清理临时文件", rejected && File.ReadAllText(path) == previous
                    && Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length == 0);
                foreach (var invalid in new[] { "{", "null", new string('x', 65537),
                    JsonSerializer.Serialize(new { Schema = 2, AppId = definition.AppId, Features = desired }),
                    JsonSerializer.Serialize(new { Schema = 1, AppId = definition.AppId + 1, Features = desired }),
                    JsonSerializer.Serialize(new { Schema = 1, AppId = definition.AppId, Features = new Dictionary<string, FeatureState> { [first] = new(true, 2) } }) })
                {
                    File.WriteAllText(path, invalid);
                    var fallback = ModConfiguration.Load(root, definition.AppId, ids, out error);
                    check("损坏、过大、错游戏或错格式配置回退全关并报告", error != null && fallback.Values.All(f => f == new FeatureState()));
                }
                ModConfiguration.Save(root, definition.AppId, ids, defaults);
                check("保存全关恢复下次默认启动", ModConfiguration.Load(root, definition.AppId, ids, out error).Values.All(f => f == new FeatureState()) && error == null);
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
