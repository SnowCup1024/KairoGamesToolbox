using data;
using game;
using HarmonyLib;
using kairo.framework.savedata;
using ui;
using static KairoMods.ControlKind;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"仅放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option SwitchOption(string label, string hint) => new(label, hint, Switch);

    private sealed class Wallet(string name, int normal)
    {
        public readonly Option Gain = Boost(name + "获得", normal);
        public readonly Option Keep = SwitchOption(name + "不减", "支付时保留余额，仍需满足原交易条件");
        public readonly Option Set = new("设置" + name, "输入所需余额", Amount);
    }

    private readonly Wallet money = new("金钱", 2), points = new("F点数", 2), coin = new("币", 1);
    private readonly Option freeBuild = SwitchOption("免费建造", "建筑和设施建造免金钱");
    private readonly Option freeInvest = SwitchOption("免费投资", "投资项目的基础金钱或点数费用归零");
    private readonly Option freeExplore = SwitchOption("免费探索", "外出探索费用归零");
    private readonly Option freeImprove = SwitchOption("免费提升", "角色提升所需费用归零");
    private readonly Option keepMaterial = SwitchOption("食材不减", "使用现有食材时保留库存");
    private readonly Option material = Boost("食材获得", 2);
    private readonly Option keepItem = SwitchOption("道具不减", "消耗普通道具时保留库存");
    private readonly Option item = Boost("道具获得");
    private readonly Option keepDeco = SwitchOption("装饰不减", "使用甜点装饰时保留已有库存");
    private readonly Option deco = Boost("装饰获得");
    private readonly Option walk = Boost("员工移速", 3, 5);
    private readonly Option cooking = Boost("员工制作速度", 1, 5);
    private readonly Option training = Boost("角色能力提升", 2);
    private readonly Option help = Boost("帮忙经验", 2);
    private readonly Option energy = SwitchOption("体力不减", "保留已有体力");
    private readonly Option rest = Boost("体力恢复");
    private readonly Option hearts = Boost("爱心获得", 2);
    private readonly Option keepHearts = SwitchOption("爱心不减", "消耗角色已有爱心时不扣除");
    private readonly Option satisfaction = Boost("顾客满意度", 2);
    private readonly Option favor = Boost("店铺好感度", 2);
    private readonly Option fever = Boost("狂热积累", 2);
    private readonly Option remake = Boost("甜点改良效果");
    private readonly Option sales = Boost("甜点销售进度");
    private readonly Option keepGoods = SwitchOption("商品不减", "普通展示柜或礼品店库存不扣除");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private bool prepared, installed, failed;
    private IntPtr owner, form, save;
    private int slot;

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("",money.Gain,points.Gain,material,walk,training,help,hearts,satisfaction,favor,fever)
            { ShowZoom = true };
        Groups = [
            new("资金与点数",money.Keep,money.Gain,money.Set,points.Keep,points.Gain,points.Set,
                coin.Keep,coin.Gain,coin.Set),
            new("食材与道具",keepMaterial,material,keepItem,item,keepDeco,deco),
            new("成长与体力",training,help,walk,cooking,energy,rest,keepHearts,hearts),
            new("经营与甜点",satisfaction,favor,fever,remake,sales,keepGoods),
            new("建造与探索",freeBuild,freeInvest,freeExplore,freeImprove),
            new("速率与缩放",gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    

    private void Bind(Type type, string method, string patch, bool post, Option[] affected, Type[]? args = null)
    {
        try
        {
            var target = AccessTools.Method(type, method, args) ?? throw new MissingMethodException(type.Name, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(target, prefix: post ? null : handler, postfix: post ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        prepared = true;
        Bind(typeof(global::S.System), "get_OpenHighspeed", nameof(UnlockSpeed), true, []);
    }

    private static void UnlockSpeed(ref int __result) => __result = Math.Max(1,__result);

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active == null) return;
        active.Ready = false;
        active.Session++;
        active.Reset();
        active.owner = IntPtr.Zero;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.frmGame_ == null || GameForm.initializing_ || app.save_ == null)
            {
                if (Ready) Leave();
                Status = "进入经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            var current = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != app.save_.Pointer || slot != current)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer,current);
            }

            Balance = global::S.Money;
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
        Bind(typeof(KfSaveManager), nameof(KfSaveManager.LoadGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(KfSaveManager), nameof(KfSaveManager.NewGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(global::form.TitleForm), nameof(global::form.TitleForm.Init), nameof(Leave), false, []);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [money.Gain, money.Keep]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [money.Keep]);
        Bind(typeof(AppData), nameof(AppData.AddFPoint), nameof(AddPoints), false, [points.Gain, points.Keep]);
        Bind(typeof(AppData), nameof(AppData.SubFPoint), nameof(SubPoints), false, [points.Keep]);
        Bind(typeof(AppData), nameof(AppData.AddCoinPoint), nameof(AddCoins), false, [coin.Gain, coin.Keep]);
        Bind(typeof(AppData), nameof(AppData.SubCoin), nameof(SubCoins), false, [coin.Keep]);

        Bind(typeof(MaterialData), nameof(MaterialData.AddStock), nameof(AddMaterial), false, [material]);
        Bind(typeof(MaterialData), nameof(MaterialData.SubStock), nameof(SubMaterial), false, [keepMaterial]);
        Bind(typeof(ItemData), nameof(ItemData.AddStock), nameof(AddItem), false, [item]);
        Bind(typeof(ItemData), nameof(ItemData.SubStock), nameof(SubItem), false, [keepItem]);
        Bind(typeof(DecoData), nameof(DecoData.AddStock), nameof(AddDeco), false, [deco]);
        Bind(typeof(DecoData), nameof(DecoData.SubStock), nameof(SubDeco), false, [keepDeco]);

        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(Walk), true, [walk]);
        Bind(typeof(Human), nameof(Human.GetCookingSpeed), nameof(Cooking), true, [cooking]);
        Bind(typeof(Character), nameof(Character.AddStatus), nameof(Training), false, [training]);
        Bind(typeof(Character), nameof(Character.AddHelpExp), nameof(Help), false, [help]);
        Bind(typeof(Character), nameof(Character.ConsumEnergy), nameof(SpendEnergy), false, [energy]);
        Bind(typeof(Character), nameof(Character.RecoverEnergy), nameof(RecoverEnergy), false, [rest]);
        Bind(typeof(Character), nameof(Character.AddHeartPoint), nameof(AddHearts), false, [hearts]);
        Bind(typeof(Character), nameof(Character.SubHeartPoint), nameof(SubHearts), false, [keepHearts]);
        Bind(typeof(Character), nameof(Character.OnAddSatisfaction), nameof(Satisfaction), false, [satisfaction]);
        Bind(typeof(Character), nameof(Character.AddShopLikeLevel), nameof(Favor), false, [favor], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddFever), nameof(Fever), false, [fever]);

        Bind(typeof(Menu), nameof(Menu.AddRemakeParam), nameof(Remake), false, [remake]);
        Bind(typeof(Menu), nameof(Menu.AddSalesGauge), nameof(Sales), false, [sales]);
        Bind(typeof(map.Building), nameof(map.Building.SubStock), nameof(SubGoods), false, [keepGoods]);
        Bind(typeof(GameForm), nameof(GameForm.GetBuildPrice), nameof(BuildPrice), true, [freeBuild]);
        Bind(typeof(ChipModel), nameof(ChipModel.GetBuildPrice), nameof(BuildPrice), true, [freeBuild]);
        Bind(typeof(InvestData), nameof(InvestData.GetBasicCost), nameof(InvestCost), true, [freeInvest]);
        Bind(typeof(SearchData), nameof(SearchData.GetCost), nameof(ExploreCost), true, [freeExplore]);
        Bind(typeof(ImproveData), nameof(ImproveData.GetCost), nameof(ImproveCost), true, [freeImprove]);
    }
}



