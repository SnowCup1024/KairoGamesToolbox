using data;
using form;
using game.ecs;
using game.map;
using HarmonyLib;
using kairo.unity.form;
using main;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string label, int normal = 1, int max = 100) =>
        new(label, $"{label} · 输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string label, string hint) => new(label, hint, Switch);

    private readonly Option keepMoney = Toggle("金钱不减", "保留已支付资金，仍需满足原有购买条件");
    private readonly Option income = Boost("资金收入", 2);
    private readonly Option setMoney = new("设置金钱", "直接设置当前资金", Amount);
    private readonly Option keepMaterial = Toggle("材料不减", "建造与研究消耗材料后保留库存");
    private readonly Option material = Boost("材料获得", 2);
    private readonly Option fillMaterials = new("补满材料", "补充至当前材料库存上限", ControlKind.Action);
    private readonly Option keepStamina = Toggle("体力不减", "允许体力不足时执行消耗体力的行动");
    private readonly Option stamina = Boost("体力恢复", 2);
    private readonly Option restoreStamina = new("恢复体力", "立即恢复至当前体力上限", ControlKind.Action);
    private readonly Option adventurerExp = Boost("冒险者经验", 2);
    private readonly Option monsterExp = Boost("友方怪物经验", 2);
    private readonly Option moveSpeed = Boost("居民移速", 2, 5);
    private readonly Option noDamage = Toggle("我方不受伤", "保护居民与友方怪物免受洞窟战斗伤害");
    private readonly Option damage = Boost("我方伤害");
    private readonly Option fastBuild = Toggle("快速施工", "正在进行的施工在下一次更新时完成");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }

    private static Gameplay? active;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private bool installed, failed;
    private IntPtr owner, form, save, systemSave;
    private int slot = -1;
    [ThreadStatic] private static bool settingMoney, settingMaterial;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Normal = new("", income, material, stamina, adventurerExp, monsterExp, moveSpeed)
            { ShowZoom = true };
        Groups =
        [
            new("资金与材料", keepMoney, income, setMoney, keepMaterial, material, fillMaterials),
            new("体力与探索", keepStamina, stamina, restoreStamina, moveSpeed),
            new("角色成长", adventurerExp, monsterExp),
            new("洞窟战斗", noDamage, damage),
            new("施工与速率", fastBuild, gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            if (app?.frmGame_ == null || app.save_ == null || app.sysSave_?.ints == null)
            {
                if (Ready) Leave();
                Status = "进入洞窟经营画面后可用";
                return;
            }

            int currentSlot = CurrentSlot(app);
            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }

            if (owner != app.Pointer || form != app.frmGame_.Pointer ||
                save != app.save_.Pointer || systemSave != app.sysSave_.Pointer || slot != currentSlot)
            {
                Reset();
                Session++;
                (owner, form, save, systemSave, slot) =
                    (app.Pointer, app.frmGame_.Pointer, app.save_.Pointer, app.sysSave_.Pointer, currentSlot);
            }

            Balance = app.GetMoney();
            Limit = Math.Max(0, app.GetMoneyLimit());
            var ints = app.save_.ints;
            int staminaIndex = AppData.SAVEI_STAMINA;
            int maxStaminaIndex = AppData.SAVEI_MAX_STAMINA;
            int currentStamina = staminaIndex >= 0 && staminaIndex < ints.Length ? ints[staminaIndex] : 0;
            int maxStamina = maxStaminaIndex >= 0 && maxStaminaIndex < ints.Length ? ints[maxStaminaIndex] : 0;
            int rankIndex = AppData.SAVEI_RANK;
            int rank = rankIndex >= 0 && rankIndex < ints.Length ? ints[rankIndex] : 0;
            Status = $"资金   {Balance:N0}     体力   {currentStamina}/{maxStamina}     洞窟排名   {rank}";
            Ready = true;
            failed = false;
        }
        catch (Exception ex)
        {
            if (Ready) Leave();
            Status = "暂时无法读取洞窟数据";
            if (!failed) warn(ex.ToString());
            failed = true;
        }
    }

    public static void Detach() => active = null;

    private static int CurrentSlot(AppData app)
    {
        var values = app.sysSave_?.ints;
        int index = AppData.SYSSAVEI_CURRENT_SAVE;
        if (values == null || index < 0 || index >= values.Length)
            throw new InvalidOperationException("当前存档槽位不可用");
        return values[index];
    }

    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        (g.owner, g.form, g.save, g.systemSave, g.slot) = (IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, -1);
    }

    private bool Owns(AppData? app)
    {
        if (app == null || app.Pointer != owner || app.frmGame_?.Pointer != form ||
            app.save_?.Pointer != save || app.sysSave_?.Pointer != systemSave) return false;
        var values = app.sysSave_?.ints;
        int index = AppData.SYSSAVEI_CURRENT_SAVE;
        return values != null && index >= 0 && index < values.Length && values[index] == slot;
    }

    private void Bind(Type type, string method, string patch, bool after, Option[] affected,
        Type[]? arguments = null)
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

    private void Install()
    {
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(AppData))
            .Where(m => m.Name is nameof(AppData.LoadGame) or nameof(AppData.ContinueGame) or nameof(AppData.NewGame)))
        {
            try { hooks.Patch(method, prefix: new HarmonyMethod(typeof(Gameplay), nameof(Leave))); }
            catch (Exception ex) { warn($"{method.Name} 无法重置面板：{ex}"); }
        }
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(AddMoney), false, [income]);
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney]);
        Bind(typeof(AppData), nameof(AppData.AddMaterial), nameof(AddMaterial), false, [material]);
        Bind(typeof(AppData), nameof(AppData.SubMaterial), nameof(SubMaterial), false, [keepMaterial]);
        Bind(typeof(AppData), nameof(AppData.CheckStamina), nameof(CheckStamina), false, [keepStamina]);
        Bind(typeof(AppData), nameof(AppData.UseStamina), nameof(UseStamina), false, [keepStamina]);
        Bind(typeof(AppData), nameof(AppData.RecoverStamina), nameof(RecoverStamina), false, [stamina]);
        Bind(typeof(ExpSystem), nameof(ExpSystem.AddExp), nameof(AddExp), false, [adventurerExp, monsterExp]);
        Bind(typeof(Chara), nameof(Chara.GetSpeedRate), nameof(MoveSpeed), true, [moveSpeed]);
        Bind(typeof(AttackSystem), nameof(AttackSystem.TakeDamage), nameof(TakeDamage), false, [noDamage, damage]);
        Bind(typeof(Construction), nameof(Construction.OnUpdate), nameof(Build), false, [fastBuild]);
        Bind(typeof(FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear]);
    }
}
