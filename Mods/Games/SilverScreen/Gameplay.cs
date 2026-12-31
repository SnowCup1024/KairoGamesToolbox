using data;
using ext.util;
using form;
using HarmonyLib;
using kairo.unity.form;
using kairo.unity.util;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"只放大正向增量，可输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option moneyGain = Boost("公司收入", 2);
    private readonly Option researchGain = Boost("研究点获得", 2);
    private readonly Option audienceGain = Boost("电影观众", 2);
    private readonly Option movieParam = Boost("电影参数", 2, 10);
    private readonly Option actorExp = Boost("演职人员经验", 1, 10);
    private readonly Option walk = Boost("演职人员移速", 1, 5);
    private readonly Option gear = Boost("游戏速率", 1, 5);

    private readonly Option keepMoney = Toggle("金钱不减", "支出时保留余额，仍需满足游戏原有资金条件");
    private readonly Option freeProduction = Toggle("免费制作电影", "免除电影制作的预算费用");
    private readonly Option fastProduction = Toggle("快速拍摄", "将拍摄等待时间缩短至一次更新");
    private readonly Option freeUpkeep = Toggle("免设施维护费", "免除电影工坊设施的维护费用");
    private readonly Option setMoney = new("设置金钱", "输入新的公司资金", Amount);
    private readonly Option setResearch = new("设置研究点", "输入新的研究点余额", Amount);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } game ? game : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save;
    private int slot;
    private long researchBalance;

    private const long BalanceLimit = 999_999_999_999L;
    private const int ResearchLimit = 999_999_999;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", moneyGain, researchGain, audienceGain, movieParam) { ShowZoom = true };
        Groups =
        [
            new("公司财务", keepMoney, moneyGain, setMoney),
            new("影片制作", freeProduction, movieParam, fastProduction, researchGain, setResearch),
            new("票房与演职人员", audienceGain, actorExp, walk),
            new("设施与速率", freeUpkeep, gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected,
        Type[] arguments)
    {
        try
        {
            var original = AccessTools.Method(type, method, arguments) ??
                throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: after ? null : handler, postfix: after ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var option in affected) option.Available = false;
            warn($"{type.Name}.{method} 无法启用：{ex}");
        }
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen(nameof(global::form.SelectForm)) == nameof(global::form.SelectForm) ? AppData.GetInstance() : null;
            var data = app?.save_;
            if (app?.frmGame_ == null || data == null)
            {
                if (Ready) Leave();
                Status = "进入电影工坊经营画面后可用";
                return;
            }

            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }

            int currentSlot = AppData.currentSaveSlot_;
            if (owner != app.Pointer || form != app.frmGame_.Pointer || save != data.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, slot) = (app.Pointer, app.frmGame_.Pointer, data.Pointer, currentSlot);
            }

            Balance = data.GetValue(AppData.SAVEL.MONEY);
            researchBalance = data.GetValue(AppData.SAVEI.RESEARCH_POINT);
            Limit = BalanceLimit;
            Status = $"资金 {Balance:N0}  ·  研究点 {researchBalance:N0}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取电影工坊数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    public static void Detach() => active = null;

    private static void Leave()
    {
        if (active is not { } game) return;
        game.Ready = false;
        game.Session++;
        game.Reset();
        game.owner = game.form = game.save = IntPtr.Zero;
    }

    private bool Owns(AppData? app) => app != null && app.Pointer == owner && app.save_?.Pointer == save &&
        app.frmGame_?.Pointer == form && AppData.currentSaveSlot_ == slot;

    private bool OwnsSave(MySecureProperty? data) => data != null && data.Pointer == save &&
        AppData.GetInstance() is { } app && Owns(app);

    private void Install()
    {
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, [], [typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, [], Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, [], [typeof(int)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, [], Type.EmptyTypes);

        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false,
            [moneyGain, keepMoney], [typeof(int)]);
        Bind(typeof(MySecureProperty), nameof(MySecureProperty.AddValue), nameof(AddResearch), false,
            [researchGain], [typeof(AppData.SAVEI), typeof(int), typeof(bool)]);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.AddAudienceNum), nameof(AddAudience), false,
            [audienceGain], [typeof(long)]);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.AddParamBonus), nameof(AddMovieParameter), false,
            [movieParam], [typeof(EnumData.MovieParam), typeof(int)]);
        Bind(typeof(CharaInfo), nameof(CharaInfo.AddExp), nameof(AddExperience), false,
            [actorExp], [typeof(int)]);
        Bind(typeof(CharaInfo), nameof(CharaInfo.GetWalkSpeed), nameof(WalkSpeed), true,
            [walk], Type.EmptyTypes);

        Bind(typeof(MovieDataMine), nameof(MovieDataMine.GetTotalCost), nameof(ProductionCost), true,
            [freeProduction], Type.EmptyTypes);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.GetStaffCost), nameof(ProductionCost), true,
            [freeProduction], Type.EmptyTypes);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.GetWorldCost), nameof(ProductionCost), true,
            [freeProduction], Type.EmptyTypes);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.GetWorldCost), nameof(ProductionCost), true,
            [freeProduction], [typeof(int)]);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.GetPublicityCost), nameof(ProductionCost), true,
            [freeProduction], Type.EmptyTypes);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.GetPublicityCost), nameof(ProductionCost), true,
            [freeProduction], [typeof(int)]);
        Bind(typeof(MovieDataMine), nameof(MovieDataMine.GetShootingEventWaitTime), nameof(ShootingWait), true,
            [fastProduction], Type.EmptyTypes);
        Bind(typeof(BuildingInfo), nameof(BuildingInfo.GetMaintenanceCost), nameof(MaintenanceCost), true,
            [freeUpkeep], Type.EmptyTypes);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.save_ is not { } data) return 0;
        if (option == setMoney) return data.GetValue(AppData.SAVEL.MONEY);
        if (option == setResearch) return data.GetValue(AppData.SAVEI.RESEARCH_POINT);
        return 0;
    }

    public override long Maximum(Option option) => option == setMoney ? BalanceLimit :
        option == setResearch ? ResearchLimit : 0;

    public override string Preview(Option action) => "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || AppData.GetInstance() is not { } app ||
            !Owns(app) || app.save_ is not { } data)
            return "当前电影工坊会话不可用";

        if (amount is not long value || value < 0) return "数值超出可输入范围";
        if (action == setMoney && value <= BalanceLimit)
        {
            data.SetValue(AppData.SAVEL.MONEY, value, true);
            Balance = data.GetValue(AppData.SAVEL.MONEY);
            return $"当前资金   {Balance:N0}";
        }
        if (action == setResearch && value <= ResearchLimit)
        {
            data.SetValue(AppData.SAVEI.RESEARCH_POINT, (int)value, true);
            researchBalance = data.GetValue(AppData.SAVEI.RESEARCH_POINT);
            return $"当前研究点   {researchBalance:N0}";
        }
        return "数值超出可输入范围";
    }
}
