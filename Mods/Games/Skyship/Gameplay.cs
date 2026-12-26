using data;
using game;
using game.battle;
using game.human;
using game.vehicle.ship.inside;
using HarmonyLib;
using main;
using static KairoMods.ControlKind;
using Point = game.Player.Point;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"{label} · 输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);
    private sealed class Resource(string name, int normal)
    {
        public readonly Option Keep = Toggle(name+"不减","保留现有余额，仍需满足交易条件");
        public readonly Option Gain = Boost(name+"获得", normal);
        public readonly Option Set = new("设置"+name,"输入新数值，受当前容量限制",Amount);
    }

    private readonly Resource cash = new("金钱",2), food = new("食物",2), oil = new("燃油",2), medals = new("奖牌",1);
    private readonly Option keepItems = Toggle("道具不减","使用普通道具和强化材料时保留库存");
    private readonly Option items = Boost("道具获得");
    private readonly Option power = Toggle("工作体力不减","我方船员工作时保留体力");
    private readonly Option rest = Toggle("强化休息","床铺恢复加成提高到游戏上限 90%");
    private readonly Option discount = Toggle("码头采购折扣","使用游戏内最高 30% 采购折扣");
    private readonly Option enhance = Toggle("强化道具增效","使用游戏内最高 30% 强化道具加成");
    private readonly Option attack = Boost("攻击速度",1,5);
    private readonly Option treasureCost = Toggle("宝物免金钱","免除宝物界面的金钱费用");
    private readonly Option material = Boost("材料入库",1,5);
    private readonly Option rank = Boost("玩家等级经验",2), crew = Boost("船员经验",2), knowledge = Boost("知识经验",2);
    private readonly Option walk = Boost("船员移速",3,5), heal = Boost("船员恢复",1,10), analysis = Boost("解析能力",1,10);
    private readonly Option hp = Toggle("生命不减","我方战斗单位免受生命损失"), sp = Toggle("战斗 SP 不减","保留我方船员战斗 SP");
    private readonly Option critical = Toggle("必定暴击","仅对参与暴击判定的我方攻击生效");
    private readonly Option damage = Boost("伤害倍率"), march = Boost("战斗移速",1,5), explore = Boost("探索速度",2,5);
    private readonly Option quest = Toggle("探索免消耗","免除探索路线和首领的出发消耗");
    private readonly Option sailing = Boost("航行速度",2,5), air = Boost("飞行器经验",2);
    private readonly Option voyage = Toggle("航行免消耗","免除出航成本"), patrol = Toggle("免费巡逻","免除巡逻派遣费用");
    private readonly Option airSmith = Toggle("免费强化飞行器","免除机体及机载装备强化的金钱和材料费用");
    private readonly Option free = Toggle("免费建造","船内设施、道路和码头建造不扣金钱");
    private readonly Option build = Toggle("快速建造","施工所需时间缩至一帧");
    private readonly Option harvest = Boost("收获积累"), facility = Boost("设施经验"), economy = Boost("城市资金经验");
    private readonly Option population = Boost("城市人口经验"), safety = Boost("城市安全度"), city = Boost("城市力量");
    private readonly Option keepSafety = Toggle("安全度不减","保留城市安全度，正向变化照常生效");
    private readonly Option smith = Toggle("免费强化装备","免除普通装备强化的金钱和材料费用");
    private readonly Option monster = Boost("怪物经验");
    private readonly Option training = Toggle("转职知识免费","免除转职时的知识需求");
    private readonly Option gear = Boost("游戏速率",1,5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private static Gameplay? active;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private readonly Resource[] resources;
    private bool installed, prepared, failed;
    private IntPtr owner, form;
    private int slot;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private static Player? PlayerNow => AppData.GetInstance()?.player_;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        resources = [cash,food,oil,medals];
        Normal = new("",cash.Gain,food.Gain,oil.Gain,rank,crew,knowledge,walk,explore,sailing,air) { ShowZoom = true };
        Groups = [
            new("资金与资源",cash.Keep,cash.Gain,cash.Set,food.Keep,food.Gain,food.Set,
                oil.Keep,oil.Gain,oil.Set,medals.Keep,medals.Gain,medals.Set),
            new("船员与成长",crew,rank,knowledge,walk,heal,analysis,training,power,rest),
            new("战斗与探索",hp,sp,damage,critical,march,explore,quest,attack),
            new("飞艇与航行",sailing,voyage,patrol,air,airSmith),
            new("建造与经营",free,build,harvest,facility,economy,population,safety,keepSafety,city,discount),
            new("装备与培养",smith,monster,treasureCost,keepItems,items,material,enhance),
            new("速率与缩放",gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool post, params Option[] affected)
    {
        try
        {
            var handler = new HarmonyMethod(typeof(Gameplay),patch);
            hooks.Patch(AccessTools.Method(type,method),prefix: post ? null : handler,postfix: post ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var item in affected) item.Available = false;
            warn($"{type.Name}.{method} 不可用：{ex}");
        }
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        prepared = true;
        Bind(typeof(Player),nameof(Player.IsOpenHighSpeedMode),nameof(Unlock),true);
    }

    private static void Unlock(ref bool __result) => __result = true;
    public static void Detach() => active = null;
    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        g.owner = IntPtr.Zero;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == "GameForm" ? AppData.GetInstance() : null;
            var player = app?.player_;
            if (player?.point_ == null || app?.frmGame_ == null)
            {
                if (Ready) Leave();
                Status = "进入游戏主画面后可用";
                return;
            }
            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            if (owner != player.Pointer || form != app.frmGame_.Pointer || slot != AppData.currentSaveSlot_)
            {
                Reset();
                Session++;
                owner = player.Pointer;
                form = app.frmGame_.Pointer;
                slot = AppData.currentSaveSlot_;
            }
            Balance = player.Money;
            Status = $"金钱   {Balance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            Leave();
            Status = "暂时无法读取游戏数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    private void Install()
    {
        Bind(typeof(AppData),"LoadGame",nameof(Leave),false,Items.ToArray());
        Bind(typeof(AppData),"NewGame",nameof(Leave),false,Items.ToArray());
        Bind(typeof(global::form.TitleForm),"Init",nameof(Leave),false);
        Bind(typeof(kairo.unity.form.FormManagerBase),"GetTargetFps",nameof(FrameRate),true,gear);
        Bind(typeof(Point),"SetValue",nameof(Change),false,resources.SelectMany(r => new[]{r.Gain,r.Keep}).ToArray());
        Bind(typeof(Player),"AddMaterial",nameof(Material),true,material);
        Bind(typeof(Player),"AddRankExp",nameof(Rank),false,rank);
        Bind(typeof(Player.State.Know),"Add",nameof(Know),false,knowledge);
        Bind(typeof(ext.game.LvupObject),"AddExp",nameof(Experience),false,crew,monster,facility,air);
        Bind(typeof(Crew),"UseWorkPow",nameof(Work),false,power);
        Bind(typeof(Player),"GetBedHealPowRatio",nameof(Rest),true,rest);
        Bind(typeof(Player),"GetWharfShopBuyPriceRatio",nameof(Discount),true,discount);
        Bind(typeof(Player),"GetPowerUpItemExeRatio",nameof(Enhance),true,enhance);
        Bind(typeof(BaseDataExt),"set_Num",nameof(Inventory),false,items,keepItems);
        Bind(typeof(Treasure),"get_Cost",nameof(TreasureCost),true,treasureCost);
        Bind(typeof(FighterBase),"GetActionSpeed",nameof(Attack),true,attack);
        Bind(typeof(Human),"GetMoveSpeed",nameof(Walk),true,walk);
        Bind(typeof(Human),"GetHealPow",nameof(Heal),true,heal);
        foreach (var type in new[]{typeof(Character),typeof(Monster)})
            Bind(type,"GetAnalyzePow",nameof(Analyze),true,analysis);
        Bind(typeof(JobData),"GetKnowUseNumJobChange",nameof(Training),true,training);
        Bind(typeof(FighterBase),"set_BattleHP",nameof(Health),false,hp,damage);
        Bind(typeof(Crew),"set_BattleSP",nameof(Spirit),false,sp);
        Bind(typeof(FighterBase),"CriticalCheck",nameof(Critical),true,critical);
        foreach (var type in new[]{typeof(DeckFighter),typeof(SearchFighter)})
            Bind(type,"GetMoveSpeed",nameof(March),true,march);
        Bind(typeof(SearchCourseData),"GetMoveSpeed",nameof(Explore),true,explore);
        Bind(typeof(Player),"GetSubQuestStamina",nameof(Quest),true,quest);
        Bind(typeof(Player),"GetSubSailingStamina",nameof(Voyage),true,voyage);
        Bind(typeof(Player),"GetCostPatrolForce",nameof(Patrol),true,patrol);
        try
        {
            hooks.Patch(AccessTools.Method(typeof(game.vehicle.VehicleBase),"GetMoveSpeed",Type.EmptyTypes),
                postfix:new HarmonyMethod(typeof(Gameplay),nameof(Sail)));
        }
        catch (Exception ex) { sailing.Available = false; warn(ex.ToString()); }
        foreach (var method in new[]{"GetSmithCost","GetSmithItemCost"})
        {
            Bind(typeof(EquipData),method,nameof(Smith),true,smith);
            Bind(typeof(SkyVehicleData),method,nameof(AirSmith),true,airSmith);
            Bind(typeof(SkyVehicleEquipData),method,nameof(AirSmith),true,airSmith);
        }
        Bind(typeof(ShipInBuild),"GetBuildTimeMax",nameof(Build),true,build);
        Bind(typeof(ShipInBuild),"AddHarvest",nameof(Harvest),false,harvest);
        Bind(typeof(City),"AddMoneyExp",nameof(Economy),false,economy);
        Bind(typeof(City),"AddPopulationExp",nameof(Population),false,population);
        Bind(typeof(City),"AddSafety",nameof(Safety),false,safety,keepSafety);
        Bind(typeof(City),"AddPower",nameof(Power),false,city);
        Construction();
    }
}
