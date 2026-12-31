using data;
using form;
using game;
using HarmonyLib;
using main;
using savedata;
using ui;
using static KairoMods.ControlKind;
using BattleCtrl = game.battle.BattleCtrl;
using BattleHuman = game.battle.BattleHuman;
using Bullet = game.battle.Bullet;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"{name} · 输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private readonly Option keepMoney = Toggle("金钱不减", "保留余额，仍需满足原有购买条件");
    private readonly Option moneyGain = Boost("金钱收入", 2);
    private readonly Option setMoney = new("设置金钱", "输入新的资金余额", Amount);
    private readonly Option researchGain = Boost("研究点获得", 2);
    private readonly Option keepResearch = Toggle("研究点不减", "研究点消费后保留当前数量");
    private readonly Option freeResearch = Toggle("免费研究", "研究项目不扣金钱与研究点");
    private readonly Option medalGain = Boost("奖牌获得", 2);
    private readonly Option keepMedals = Toggle("奖牌不减", "保留奖牌余额，仍需满足原有兑换条件");
    private readonly Option freeBuild = Toggle("免费建设", "免除建设和道路的金钱扣款，保留原有建设条件");
    private readonly Option freeUpkeep = Toggle("免维护费", "免除基地设施维护费用");
    private readonly Option fastBuild = Toggle("快速建造", "已有建设在下一次设施更新时完成");
    private readonly Option freeEquipment = Toggle("装备安装免费", "免除安装装备时的费用");
    private readonly Option keepItems = Toggle("物资不减", "使用道具与素材时保留库存");
    private readonly Option itemGain = Boost("物资获得");
    private readonly Option fillItems = new("补充已有物资", "只补充已有库存的道具与素材", ControlKind.Action);
    private readonly Option staminaGain = Boost("队员体力恢复", 2);
    private readonly Option keepStamina = Toggle("队员体力不减", "队员消耗体力后保留当前数量");
    private readonly Option walk = Boost("队员移速", 2, 5);
    private readonly Option battleWalk = Boost("战斗移速", 1, 5);
    private readonly Option battleDamage = Boost("战斗伤害", 1, 5);
    private readonly Option battleGuard = Toggle("战斗免伤", "本地队员受到的战斗伤害归零");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    [ThreadStatic] private static int buildingDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, researchGain, medalGain, staminaGain, walk) { ShowZoom = true };
        Groups =
        [
            new("基地与研究", keepMoney, moneyGain, setMoney, keepResearch, researchGain, freeResearch, keepMedals, medalGain),
            new("建设与物资", freeBuild, freeUpkeep, fastBuild, freeEquipment, keepItems, itemGain, fillItems),
            new("队员与战斗", keepStamina, staminaGain, walk, battleWalk, battleDamage, battleGuard),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected, Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments);
            if (original == null) throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    private void Scope(Type type, string name, Option option, Type[]? arguments = null)
    {
        try
        {
            var original = AccessTools.Method(type, name, arguments);
            if (original == null) throw new MissingMethodException(type.FullName, name);
            hooks.Patch(original,
                prefix: new HarmonyMethod(typeof(Gameplay), nameof(BeginBuild)),
                finalizer: new HarmonyMethod(typeof(Gameplay), nameof(EndBuild)));
        }
        catch (Exception ex)
        {
            option.Available = false;
            warn($"{type.Name}.{name} 无法启用：{ex}");
        }
    }

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        g.owner = g.form = g.save = IntPtr.Zero;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.frmGame_ == null || app.map_ == null || app.save_ == null)
            {
                if (Ready) Leave();
                Status = "进入星球经营画面后可用";
                return;
            }
            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, currentSlot);
            }
            Balance = app.GetMoney();
            Limit = Math.Max(0, app.GetMoneyMax());
            Status = $"金钱   {Balance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取基地数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.save_?.Pointer == save;

    private void Install()
    {
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(TitleForm), "Init", nameof(Leave), false, []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [moneyGain]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney, freeBuild]);
        Bind(typeof(AppData), nameof(AppData.AddResearchPoint), nameof(AddResearch), false, [researchGain],
            [typeof(int), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.SubResearchPoint), nameof(SubResearch), false, [keepResearch],
            [typeof(int), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddMedal), nameof(AddMedal), false, [medalGain]);
        Bind(typeof(AppData), nameof(AppData.SubMedal), nameof(SubMedal), false, [keepMedals]);
        Bind(typeof(AppData), nameof(AppData.GetTotalUpkeep), nameof(Upkeep), true, [freeUpkeep]);
        Bind(typeof(Building), nameof(Building.Update), nameof(Build), false, [fastBuild]);
        Bind(typeof(KenkyuuData), nameof(KenkyuuData.GetCostMoney), nameof(ResearchCost), true, [freeResearch]);
        Bind(typeof(KenkyuuData), nameof(KenkyuuData.GetCostKenkyuuPt), nameof(ResearchCost), true, [freeResearch]);
        Bind(typeof(ItemData), nameof(ItemData.AddStockNum), nameof(AddStock), false, [itemGain]);
        Bind(typeof(ItemData), nameof(ItemData.SubStockNum), nameof(SubStock), false, [keepItems],
            [typeof(int), typeof(bool)]);
        Bind(typeof(ItemData), nameof(ItemData.GetToritsukeCost), nameof(EquipmentCost), true, [freeEquipment]);
        Bind(typeof(Human), nameof(Human.AddStamina), nameof(AddStamina), false, [staminaGain]);
        Bind(typeof(Human), nameof(Human.SubStamina), nameof(SubStamina), false, [keepStamina]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [walk]);
        Bind(typeof(BattleHuman), nameof(BattleHuman.GetMoveSpeed), nameof(BattleWalk), true, [battleWalk]);
        Bind(typeof(BattleHuman), nameof(BattleHuman.SubHp), nameof(BattleHealth), false, [battleGuard],
            [typeof(int), typeof(bool), typeof(Bullet)]);
        Bind(typeof(BattleCtrl), nameof(BattleCtrl.CalcDamage), nameof(BattleHit), true, [battleDamage],
            [typeof(BattleHuman), typeof(BattleHuman), typeof(bool)]);

        Scope(typeof(GameForm), nameof(GameForm.BuildRun), freeBuild, [typeof(kairo.unity.type.Location)]);
        Scope(typeof(GameForm), nameof(GameForm.BuildGroundRun), freeBuild, [typeof(kairo.unity.type.Location)]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildRoadPrice), nameof(RoadPrice), true, [freeBuild],
            [typeof(ChipModel), typeof(bool)]);
    }
}


