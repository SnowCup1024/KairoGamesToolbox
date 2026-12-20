using Marshal = System.Runtime.InteropServices.Marshal;
using HarmonyLib;
using Il2CppInterop.Runtime;
using kairo.unity.ui;
using main;
using GameForm = form.GameForm;
using SettingSub = form.SettingSub;
using ItemId = MyFormEditor.SettingEx.ITEM_ID;
using game;
using static KairoMods.ControlKind;
using Character = game.Character;

namespace KairoMods;

internal sealed class Gameplay : Controls
{
    private readonly Option keepCash = new("金钱不减", "支付时保留余额，仍需满足购买条件", Switch);
    private readonly Option income = new("金钱收入", "只放大正向收入，不影响手动设置", Factor);
    private readonly Option set = new("设置金钱", "输入新的余额，可低于当前余额", Amount);
    private readonly Option keepPoints = new("点数不减", "使用点数时保留余额", Switch);
    private readonly Option points = new("点数获得", "增加获得量，遵循各类点数上限", Factor);
    private readonly Option keepFood = new("食材不减", "消耗食材时保留库存", Switch);
    private readonly Option food = new("食材获得", "只放大新增的食材数量", Factor);
    private readonly Option fill = new("补满已有食材", "仅补充已发现且有库存的食材", ControlKind.Action);
    private readonly Option keepGifts = new("宝物不减", "使用宝物时保留数量", Switch);
    private readonly Option gifts = new("宝物获得", "遵循每种宝物各自的持有上限", Factor);
    private readonly Option experience = new("角色经验", "仅放大获得的角色经验", Factor);
    private readonly Option staff = new("员工经验", "仅放大获得的员工经验", Factor);
    private readonly Option speed = new("员工移速", "仅调整店员移动，最高 5 倍", Factor, 5);
    private readonly Option free = new("免费建造", "建筑费用归零，保留解锁条件", Switch);
    private readonly Option gear = new("变速齿轮", "经营模拟倍率，与原生快档叠加，最高 5 倍", Factor, 5);
    private readonly Option fever = new("狂热积累", "提高 FEVER 增量，保留触发条件", Factor);

    public override Group[] Groups { get; }
    private static Gameplay? active;
    private readonly Action<string> warn;
    private IntPtr form, inventory;
    private int slot;
    private bool failedRead;

    private readonly Harmony hooks;
    private bool installed, settingsBound;
    private bool advancing;
    [ThreadStatic] private static int clerkDepth;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        Groups = new[]
        {
            new Group("资金与点数", keepCash, income, set, keepPoints, points),
            new Group("食材与宝物", keepFood, food, fill, keepGifts, gifts),
            new Group("成长与经营", gear, experience, staff, speed, free, fever)
        };
    }

    // Resolving AppData through Harmony triggers its native class initializer.
    // Check an already running form through KairoLibrary before touching game types.
    private static string? BaseScreen()
    {
        var manager = IApplication.GetCurrentApp()?.GetFormManager();
        if (manager == null) return null;
        for (int i = manager.GetFormsNum()-1; i >= 0; i--)
        {
            var screen = manager.GetForm(i);
            if (screen == null) continue;
            var klass = IL2CPP.il2cpp_object_get_class(screen.Pointer);
            if (klass == IntPtr.Zero) continue;
            var name = Marshal.PtrToStringUTF8(IL2CPP.il2cpp_class_get_name(klass));
            if (name is nameof(GameForm) or "TitleForm") return name;
        }
        return null;
    }

    // The native options must be available even if the overlay has never opened.
    // Wait for game UI initialization before resolving any Assembly-CSharp classes.
    public override void Prepare()
    {
        if (settingsBound) return;
        try
        {
            if (BaseScreen() == null) return;
            settingsBound = true;
            hooks.Patch(AccessTools.Method(typeof(SettingSub), nameof(SettingSub.SwitchSpeed)),
                postfix: new HarmonyMethod(typeof(Gameplay), nameof(ApplySpeed)));
            hooks.Patch(AccessTools.Method(typeof(MyFormEditor.SettingBase), nameof(MyFormEditor.SettingBase.SetLock)),
                prefix: new HarmonyMethod(typeof(Gameplay), nameof(UnlockSpeed)));
        }
        catch (Exception ex)
        {
            settingsBound = true;
            warn($"原生速度选项无法启用：{ex}");
        }
    }

    private static void UnlockSpeed(ItemId __0, ref bool __1)
    {
        if (__0 == ItemId.SPEED) __1 = false;
    }

    private static void ApplySpeed(int __0)
    {
        // SwitchSpeed ignores the user's selection before day 51. Apply only
        // that preference, leaving the actual day and unlock flag untouched.
        var values = AppData.GetInstance()?.sysSave_?.ints;
        int index = AppData.SYSSAVEI_FAST_MODE;
        if (values != null && index >= 0 && index < values.Length && __0 is 0 or 1)
            values[index] = __0;
    }

    private void Install()
    {
        active = this;
        // Invalidate effects before deserialization, including reloads of the same slot.
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(LeaveSession), false, Items.ToArray());
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(LeaveSession), false, Items.ToArray());
        Bind(typeof(global::form.TitleForm), nameof(global::form.TitleForm.Init), nameof(LeaveSession), false);
        Bind(typeof(AppData), nameof(AppData.AddMoney), nameof(Money), false, keepCash, income);
        Bind(typeof(AppData), nameof(AppData.AddProperty), nameof(Property), false, keepCash, income);
        Bind(typeof(GameForm), nameof(GameForm._update), nameof(Advance), true, gear);
        Bind(typeof(Point), nameof(Point.AddValue), nameof(GainPoints), false, keepPoints, points);
        Bind(typeof(Point), nameof(Point.SubValue), nameof(SpendPoints), false, keepPoints);
        Bind(typeof(Ingredient), nameof(Ingredient.AddHaveNum), nameof(Food), false, keepFood, food);
        Bind(typeof(Treasure), nameof(Treasure.AddHaveNum), nameof(Gifts), false, keepGifts, gifts);
        Bind(typeof(Character), nameof(Character.AddExp), nameof(Experience), false, experience, staff);
        try
        {
            hooks.Patch(AccessTools.Method(typeof(Clerk), nameof(Clerk.Script_AddExp)),
                prefix: new HarmonyMethod(typeof(Gameplay), nameof(BeginWork)),
                postfix: new HarmonyMethod(typeof(Gameplay), nameof(EndWork)));
        }
        catch (Exception ex) { staff.Available = false; warn(ex.ToString()); }
        Bind(typeof(Character), nameof(Character.GetClerkMoveSpeedRate), nameof(Speed), true, speed);
        Bind(typeof(Architecture), nameof(Architecture.GetBuildCost), nameof(Build), true, free);
        Bind(typeof(AppData), nameof(AppData.AddFever), nameof(Fever), false, fever);

        void Bind(Type type, string method, string patch, bool after, params Option[] affected)
        {
            try
            {
                var handler = new HarmonyMethod(typeof(Gameplay), patch);
                hooks.Patch(AccessTools.Method(type, method), prefix: after ? null : handler, postfix: after ? handler : null);
            }
            catch (Exception ex)
            {
                foreach (var option in affected) option.Available = false;
                warn($"{type.Name}.{method} 无法启用：{ex}");
            }
        }
    }

    private static void LeaveSession()
    {
        if (active == null) return;
        active.Ready = false;
        active.Session++;
        active.Reset();
    }

    public static void Detach() => active = null;

    private static AppData? Playing()
    {
        var app = AppData.GetInstance();
        return app?.frmGame_?.IsInited == true &&
            (app.frmTitle_ == null || !app.IsTopForm(app.frmTitle_)) ? app : null;
    }

    public override void Refresh()
    {
        try
        {
            if (!installed && BaseScreen() != nameof(GameForm))
            {
                Ready = false;
                Status = "进入经营主画面后可用";
                return;
            }
            var app = Playing();
            if (!installed && app != null)
            {
                Install();
                installed = true;
            }
            var next = app?.frmGame_?.Pointer ?? IntPtr.Zero;
            var data = app?.ingredientList_?.Pointer ?? IntPtr.Zero;
            int current = app == null ? -1 : AppData.currentSaveSlot_;
            if (form != next || slot != current || inventory != data)
            {
                Reset();
                Session++;
                (form, slot, inventory) = (next, current, data);
                if (app != null) DescribePoints(app);
            }
            Ready = app != null;
            if (app == null) { Status = "进入经营画面后可用"; return; }
            Balance = app.GetMoney();
            Limit = AppData.GetMoneyMax();
            set.Available = Limit > 0;
            fill.Available = data != IntPtr.Zero && Ingredient.HAVE_NUM_MAX > 0;
            Status = Balance > 999_999_999_999L ? $"金钱   {Balance:0.###E+0}" : $"金钱   {Balance:N0}";
            failedRead = false;
        }
        catch (Exception ex)
        {
            Ready = false;
            Status = "无法读取当前经营状态";
            if (!failedRead) warn(ex.ToString());
            failedRead = true;
            Reset();
        }
    }

    private void DescribePoints(AppData app)
    {
        points.Hint = keepPoints.Hint = "作用于两种点数，不含金钱";
        try
        {
            var list = app.pointList_;
            if (list == null || list.Count < 2) return;
            string first = list[0]?.data_?.name_ ?? "";
            string second = list[1]?.data_?.name_ ?? "";
            if (first.Length is > 0 and <= 8 && second.Length is > 0 and <= 8)
                points.Hint = keepPoints.Hint = $"点数：{first}、{second}";
        }
        catch (Exception ex) { warn($"点数名称读取失败：{ex.Message}"); }
    }

    public override string Preview(Option action) => $"每种补至 {Ingredient.HAVE_NUM_MAX:N0} 份";

    public override string Execute(Option action, long? amount)
    {
        var app = Playing();
        if (!Ready || app == null || !action.Available || app.frmGame_.Pointer != form ||
            AppData.currentSaveSlot_ != slot || BaseScreen() != nameof(GameForm))
            return "当前经营会话不可用";
        if (action == set)
        {
            long max = AppData.GetMoneyMax();
            if (amount is not long value || value < 0 || value > max || max <= 0) return "金额超出上限";
            app.SetMoney(value);
            return $"当前金钱   {app.GetMoney():N0}";
        }
        if (action != fill || app.ingredientList_ == null || app.ingredientList_.Pointer != inventory)
            return "食材列表已变化，请重试";
        var list = app.ingredientList_;
        int count = 0, cap = Ingredient.HAVE_NUM_MAX;
        for (int i = 0; i < list.Count; i++)
        {
            var item = list[i];
            if (item == null || !item.isFind_ || item.haveNum_ <= 0 || item.haveNum_ >= cap) continue;
            item.AddHaveNum(cap - item.haveNum_);
            if (item.haveNum_ == cap) count++;
        }
        return count > 0 ? $"已补满 {count} 种食材" : "没有需要补充的已有食材";
    }

    // Modify positive deltas only. Preserve the original award when the game
    // uses a sentinel cap or is already handling an overflow reward.
    private static int Gain(int value, int factor, int limit = int.MaxValue, int owned = 0)
    {
        if (value <= 0 || factor <= 1 || limit <= 0 || owned < 0) return value;
        return (int)Math.Max(value, Math.Min((long)value * factor, (long)limit - owned));
    }

    private static void Money(AppData __instance, ref long __0)
    {
        if (active is not { Ready: true } g) return;
        if (__0 < 0 && g.keepCash.Enabled) __0 = 0;
        if (__0 <= 0 || !g.income.Enabled) return;
        long room = AppData.GetMoneyMax() - Math.Max(0, __instance.GetMoney());
        if (room > __0) __0 = __0 > room / g.income.Value ? room : __0 * g.income.Value;
    }

    // AddProperty handles MONEY inline. Other property kinds delegate to
    // Point.AddValue, so they must not be multiplied at both levels.
    private static void Property(AppData __instance, AppData.PROPERTY_TYPE __0, ref int __1)
    {
        if (__0 != AppData.PROPERTY_TYPE.MONEY) return;
        long amount = __1;
        Money(__instance, ref amount);
        __1 = (int)Math.Min(int.MaxValue, amount);
    }

    private static void SpendPoints(ref int __0)
    {
        if (__0 > 0 && active is { Ready: true } g && g.keepPoints.Enabled) __0 = 0;
    }

    private static void GainPoints(Point __instance, ref int __0)
    {
        if (active is not { Ready: true } g) return;
        if (__0 < 0 && g.keepPoints.Enabled) __0 = 0;
        if (__0 > 0 && g.points.Enabled && __instance.data_ != null)
            __0 = Gain(__0, g.points.Value, __instance.data_.max_, __instance.value_);
    }

    private static void Food(Ingredient __instance, ref int __0)
    {
        if (active is not { Ready: true } g) return;
        if (__0 < 0 && g.keepFood.Enabled) __0 = 0;
        if (__0 > 0 && g.food.Enabled)
            __0 = Gain(__0, g.food.Value, Ingredient.HAVE_NUM_MAX, __instance.haveNum_);
    }

    private static void Gifts(Treasure __instance, ref int __0)
    {
        if (active is not { Ready: true } g) return;
        if (__0 < 0 && g.keepGifts.Enabled) __0 = 0;
        if (__0 > 0 && g.gifts.Enabled)
            __0 = Gain(__0, g.gifts.Value, __instance.GetHaveNumMax(), __instance.haveNum_);
    }

    // Work rewards use Character.AddExp inside Clerk.Script_AddExp.
    // AddStaffExp itself is a shared empty method in this game build.
    private static void BeginWork() => clerkDepth++;
    private static void EndWork() => clerkDepth--;

    private static void Experience(Character __instance, ref int __0)
    {
        if (__0 <= 0 || active is not { Ready: true } g) return;
        var source = clerkDepth > 0 && g.staff.Enabled ? g.staff : g.experience;
        if (source.Enabled) __0 = Gain(__0, source.Value, int.MaxValue, __instance.exp_);
    }

    // Mirror the game's fast mode: repeat only the simulation step, never
    // dispatch extra mouse, keyboard, GUI or rendering frames.
    private static void Advance(GameForm __instance)
    {
        if (active is not { Ready: true } g || !g.gear.Enabled || g.advancing || __instance.Pointer != g.form) return;
        g.advancing = true;
        try
        {
            var app = AppData.GetInstance();
            for (int i = 1; i < g.gear.Value; i++)
            {
                if (!g.Ready || app == null || !__instance.IsInited || !app.IsTopForm(__instance)) break;
                __instance._update();
            }
        }
        catch (Exception ex)
        {
            g.gear.Value = 1;
            g.warn($"变速已停止：{ex}");
        }
        finally { g.advancing = false; }
    }

    private static void Speed(ref int __result)
    {
        if (active is { Ready: true } g && g.speed.Enabled) __result = Gain(__result, g.speed.Value);
    }

    private static void Build(ref int __result)
    {
        if (__result > 0 && active is { Ready: true } g && g.free.Enabled) __result = 0;
    }

    private static void Fever(AppData __instance, ref int __0)
    {
        if (__0 > 0 && active is { Ready: true } g && g.fever.Enabled)
            __0 = Gain(__0, g.fever.Value, __instance.GetFeverMax());
    }
}
