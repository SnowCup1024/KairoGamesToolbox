using KairoMods.SkyshipQuestStory;
using KairoMods.Protocol;
using KairosoftGameToolbox.Services;

static class SkyshipChecks
{
    public static void Run(Action<string, bool> check)
    {
        var state = new ControlState();
        check("飞空艇合并后四项默认关闭且倍率为 1", state.Snapshot().Count == 4 && state.Snapshot().Values.All(s => !s.Enabled && s.Multiplier == 1));
        foreach (var multiplier in new[] { 0, 1, 50 })
            check($"飞空艇 {multiplier} 倍按实际扣除返还", ControlState.Refund(100, 90, -50, new(true, multiplier), 10000) == 10 * (multiplier + 1));
        check("飞空艇金钱扣 100 在 50 倍时净增 5000", 3600 + ControlState.Refund(3700, 3600, -1, new(true, 50), long.MaxValue) == 8700);
        check("飞空艇金钱扣 2000 在 50 倍时净增 100000", 1500 + ControlState.Refund(3500, 1500, -2000, new(true, 50), long.MaxValue) == 103500);
        check("飞空艇食物首次实际扣除即可返还", 24 + ControlState.Refund(25, 24, -1, new(true, 50), 100) == 75);
        check("飞空艇正常收入不放大", ControlState.Refund(100, 110, 10, new(true, 50), 10000) == 0);
        check("飞空艇关闭不返还", ControlState.Refund(100, 90, -10, new(false, 50), 10000) == 0);
        check("飞空艇到达上限补至上限", 90 + ControlState.Refund(100, 90, -10, new(true, 50), 100) == 100);
        check("飞空艇道具 3 减到 1 在 50 倍时封顶 99", 1 + ControlState.Refund(3, 1, -1, new(true, 50), 99) == 99);
        check("飞空艇装备实际日志保持净增 50", ControlState.Refund(1, 0, -1, new(true, 50), 99) == 51);
        check("飞空艇大数封顶运算不溢出", ControlState.Refund(long.MaxValue, 0, -1, new(true, 50), long.MaxValue) == long.MaxValue);
        check("飞空艇 0 倍只补原数量", ControlState.Refund(3, 1, -2, new(true, 0), 99) == 2);
        check("飞空艇异常余额不返还", ControlState.Refund(10, -1, -11, new(true, 0), 100) == 0);
        check("飞空艇未知库存类型不修改", ControlState.InventoryFeature("data.Unknown") == null && ControlState.InventoryFeature("data.MaterialData") == null);
        check("飞空艇同类库存合并为道具", new[] { "data.ItemData", "data.EquipData", "data.AbilityData", "data.SkyVehicleData", "data.SkyVehicleEquipData", "data.SugorokuItem" }.All(t => ControlState.InventoryFeature(t) == "itemReverse"));
        check("飞空艇两类设施合并", ControlState.InventoryFeature("data.ShipInChipModel") == "buildingReverse" && ControlState.InventoryFeature("data.WharfChipModel") == "buildingReverse");
        var desired = state.Snapshot(); desired["itemReverse"] = new(true, 50);
        check("飞空艇配置完整集合可设置", state.Configure(desired) == null && state.Get("itemReverse").Enabled);
        desired["itemReverse"] = new(true, 2);
        check("飞空艇拒绝非法倍率且配置原子保持", state.Configure(desired) != null && state.Get("itemReverse").Multiplier == 50);
        desired.Remove("itemReverse");
        check("飞空艇拒绝不完整配置", state.Configure(desired) != null);
        var guard = new ConsumptionGuard();
        check("飞空艇首次真实绝对消费参与结算", guard.Enter("point:food@1"));
        check("飞空艇同对象嵌套只结算一次", !guard.Enter("point:food@1"));
        check("飞空艇合并资源的不同 ID 互不干扰", guard.Enter("point:oil@1")); guard.Exit("point:oil@1");
        guard.Exit("point:food@1");
        check("飞空艇后续绝对扣除可结算", guard.Enter("point:food@1")); guard.Exit("point:food@1");
        guard.BeginLoad();
        check("飞空艇加载期间不结算", !guard.Enter("item@1")); guard.BeginLoad(); guard.EndLoad();
        check("飞空艇嵌套加载仍受保护", !guard.Enter("item@1")); guard.EndLoad();
        check("飞空艇读档结束后首次消费立即结算", guard.Enter("point:food@1")); guard.Exit("point:food@1");
        guard.Refunding = true;
        check("飞空艇返还不会再触发结算", !guard.Enter("item@1")); guard.Refunding = false;
        try { guard.Enter("item@1"); throw new InvalidOperationException(); }
        catch (InvalidOperationException) { }
        finally { guard.Exit("item@1"); }
        check("飞空艇异常清理后可继续结算", guard.Enter("item@1")); guard.Exit("item@1");
        var definition = BundledModService.ForGame(4424950)!;
        check("飞空艇工具箱四项功能与模组一致", definition.Features.Select(f => f.Id).ToHashSet().SetEquals(ControlState.FeatureIds));
        check("飞空艇四语言名称说明与日志名完整", definition.Features.All(f => new[] { "zh-CN", "zh-TW", "en", "ja" }.All(l =>
            !string.IsNullOrWhiteSpace(f.Names.GetValueOrDefault(l)) && !string.IsNullOrWhiteSpace(f.Descriptions.GetValueOrDefault(l)) && !string.IsNullOrWhiteSpace(f.LogNames?.GetValueOrDefault(l)))));
        check("飞空艇结果日志可翻译", ModLogReader.Format("ResourceResult | time=2026-09-30T00:00:00+08:00 | resource=itemReverse | before=3 | after=4 | delta=1", definition, "zh-CN").Text.Contains("道具库存"));
        check("已知运行组件启动消息不占用用户日志", ModLogReader.Format("[Info   : BepInEx] Chainloader startup complete", definition, "zh-CN").Text == "");
        check("运行组件警告与错误保持可见", ModLogReader.Format("[Warning:InteropManager] Failed to preload library", definition, "zh-CN").Text.Contains("Failed")
            && ModLogReader.Format("[Error  : BepInEx] Failure", definition, "zh-CN").Error);
        check("开发模式保留启动原始诊断", ModLogReader.Format("[Info   : BepInEx] startup", definition with { Development = true }, "zh-CN").Text.Contains("startup"));
        check("模组就绪提示显示中文", ModLogReader.Format("[Info] Skyship control hooks ready | hooks=28 | features=4 | default OFF", definition, "zh-CN").Text == "模组已就绪，共 4 项功能。");
        foreach (var language in new[] { "zh-CN", "zh-TW", "en", "ja" })
            check("模组就绪提示语言完整 " + language, !ModLogReader.Format("Skyship control hooks ready | features=4", definition, language).Text.Contains("hooks"));
        var bytes = "System.Collections.Generic.List`1<System.Byte>";
        var match = GameSignatures.Find(typeof(Fixture), "Load", new[] { bytes }, "System.Void");
        check("游戏控制按 Cecil 泛型签名匹配运行时重载", match.GetParameters()[0].ParameterType == typeof(List<byte>));
        var nested = "System.Collections.Generic.Dictionary`2<System.Int32,System.Collections.Generic.List`1<System.Byte[]>>";
        check("游戏控制支持嵌套泛型与数组参数", GameSignatures.Find(typeof(Fixture), "Nested", new[] { nested }, "System.Void") != null);
        check("游戏控制支持引用及多维数组签名", GameSignatures.TypeName(typeof(int).MakeByRefType()) == "System.Int32&"
            && GameSignatures.TypeName(typeof(byte[,])) == "System.Byte[,]");
        Reject("游戏控制拒绝错误泛型实参", new[] { "System.Collections.Generic.List`1<System.Int32>" }, "System.Void");
        Reject("游戏控制拒绝错误返回类型", new[] { bytes }, "System.Int32");
        void Reject(string label, string[] parameters, string returns)
        {
            try { GameSignatures.Find(typeof(Fixture), "Load", parameters, returns); check(label, false); }
            catch (MissingMethodException) { check(label, true); }
        }
    }
    public static async Task RunPipeAsync(Action<string, bool> check)
    {
        string directory = Path.Combine(Path.GetTempPath(), "SkyshipControl-" + Guid.NewGuid().ToString("N"));
        using var server = new GameControlServer(directory);
        server.Start(ex => check("飞空艇管道异常: " + ex.Message, false));
        var state = new ControlState();
        var session = Guid.NewGuid().ToString("N");
        int applied = 0;
        ModControlResponse Handle(ModControlRequest request)
        {
            string? error = request.Protocol != 2 ? "Invalid protocol" : request.Action == "set" ? state.Configure(request.Features)
                : request.Action == "status" ? null : "Unknown action";
            if (request.Action == "set" && error == null) applied++;
            return new(2, 4424950, directory, session, true, state.Snapshot(), error);
        }
        async Task<ModControlResponse> Pump(Task<ModControlResponse> task)
        {
            while (!task.IsCompleted) { server.Pump(Handle); await Task.Delay(10); }
            return await task;
        }
        var initial = await Pump(ModControlClient.SendFeaturesAsync(4424950, directory));
        check("飞空艇真实管道身份与默认配置一致", initial.AppId == 4424950 && initial.Features.Count == 4 && initial.Features.Values.All(f => !f.Enabled));
        var desired = state.Snapshot(); desired["itemReverse"] = new(true, 50);
        var pending = ModControlClient.SendFeaturesAsync(4424950, directory, desired);
        await Task.Delay(100);
        check("飞空艇后台收到指令不会自行修改", applied == 0);
        var response = await Pump(pending);
        check("飞空艇主线程泵确认全量配置与会话", applied == 1 && response.Session == initial.Session && response.Features["itemReverse"] == new FeatureState(true, 50));
        var expired = ModControlClient.SendFeaturesAsync(4424950, directory, new ControlState().Snapshot());
        try { await expired; } catch (Exception ex) when (ex is IOException or OperationCanceledException) { }
        server.Pump(Handle);
        check("飞空艇过期设置不补执行", applied == 1 && state.Get("itemReverse").Enabled);
    }
    private sealed class Fixture
    {
        public void Load(List<byte> bytes) { }
        public void Load(byte[] bytes) { }
        public void Nested(Dictionary<int, List<byte[]>> values) { }
    }
}
