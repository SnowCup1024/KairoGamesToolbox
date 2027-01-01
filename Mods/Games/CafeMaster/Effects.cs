using data;
using form;
using game;
using HarmonyLib;
using savedata;
using ui;

namespace KairoMods;

internal sealed partial class Gameplay
{
    [ThreadStatic] private static int moneyDepth;
    private void Install()
    {
        Bind(typeof(SaveManager), nameof(SaveManager.OnLoadGame), nameof(Leave), false, Items.ToArray(), Type.EmptyTypes);
        Bind(typeof(SaveManager), nameof(SaveManager.OnNewGame), nameof(Leave), false, Items.ToArray(), [typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>)]);
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false, Items.ToArray(), Type.EmptyTypes);
        try {
            var end = new HarmonyMethod(typeof(Gameplay), nameof(EndMoney));
            foreach (var (type, handler) in new[] { (typeof(int), nameof(AddMoneyInt)), (typeof(long), nameof(AddMoneyLong)) }) {
                var target = AccessTools.Method(typeof(AppData), nameof(AppData.AddMoney), [type, typeof(int)]) ?? throw new MissingMethodException("AppData.AddMoney");
                hooks.Patch(target, prefix: new HarmonyMethod(typeof(Gameplay), handler), finalizer: end);
            }
        } catch (Exception ex) { income.Available = false; keepMoney.Available = false; warn($"AppData.AddMoney 无法启用：{ex}"); }
        Bind(typeof(AppData), nameof(AppData.SubMoney), nameof(SubMoney), false, [keepMoney], [typeof(long), typeof(int)]);
        Bind(typeof(AppData), nameof(AppData.AddPoint), nameof(AddPoint), false, [pointGain, keepPoint], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.SubPoint), nameof(SubPoint), false, [keepPoint], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.AddMedal), nameof(AddMedal), false, [medalGain, keepMedal], [typeof(long)]);
        Bind(typeof(AppData), nameof(AppData.SubMedal), nameof(SubMedal), false, [keepMedal], [typeof(long)]);
        Bind(typeof(Human), nameof(Human.GetMoveSpeed), nameof(StaffMove), true, [staffSpeed], Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.GetMakeTime), nameof(MakeTime), true, [makeSpeed], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.AddRequestPoint), nameof(RequestPoints), false, [requestPoint], [typeof(int)]);
        Bind(typeof(Human), nameof(Human.AddSatisfactionPoint), nameof(Satisfaction), false, [satisfaction], [typeof(int), typeof(string)]);
        Bind(typeof(ClerkData), nameof(ClerkData.GetLevelUpCost), nameof(TrainingCost), true, [freeTraining], Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.GetHallAddCheapCost), nameof(HallCost), true, [freeHall], Type.EmptyTypes);
        Bind(typeof(AppData), nameof(AppData.GetKitchecnAddCheapCost), nameof(KitchenCost), true, [freeKitchen], Type.EmptyTypes);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, [gear], Type.EmptyTypes);
    }
    private static long Gain(long value, long current, Option option, long limit = BalanceLimit)
    {
        if (value <= 0 || !option.Enabled || current < 0 || current >= limit) return value;
        long room = limit - current;
        return value > room / option.Value ? room : value * option.Value;
    }
    private static int Scale(int value, Option option) => value <= 0 || !option.Enabled ? value : (int)Math.Min(int.MaxValue / 2L, (long)value * option.Value);
    private static void AddMoneyInt(AppData __instance, ref int __0)
    {
        bool outer = moneyDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else if (__0 > 0) __0 = (int)Math.Min(int.MaxValue, Gain(__0, Read(__instance, SaveData.SAVEL_MONEY), g.income));
    }
    private static void AddMoneyLong(AppData __instance, ref long __0)
    {
        bool outer = moneyDepth++ == 0;
        if (!outer || Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) __0 = 0;
        else if (__0 > 0) __0 = Gain(__0, Read(__instance, SaveData.SAVEL_MONEY), g.income);
    }
    private static Exception? EndMoney(Exception? __exception) { moneyDepth = Math.Max(0, moneyDepth - 1); return __exception; }
    private static void SubMoney(AppData __instance, ref long __0) { if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0; }
    private static void AddPoint(AppData __instance, ref long __0) {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepPoint.Enabled ? 0 : Gain(__0, Read(__instance, SaveData.SAVEL_POINT), g.pointGain);
    }
    private static void SubPoint(AppData __instance, ref long __0) { if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepPoint.Enabled) __0 = 0; }
    private static void AddMedal(AppData __instance, ref long __0) {
        if (Live is not { } g || !g.Owns(__instance)) return;
        __0 = __0 < 0 && g.keepMedal.Enabled ? 0 : Gain(__0, Read(__instance, SaveData.SAVEL_MEDAL), g.medalGain);
    }
    private static void SubMedal(AppData __instance, ref long __0) { if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMedal.Enabled) __0 = 0; }
    private static void StaffMove(Human __instance, ref float __result) {
        if (__result > 0 && Live is { } g && g.staffSpeed.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app) &&
            (__instance.type_ == Human.TYPE_CLERK_HALL || __instance.type_ == Human.TYPE_CLERK_KITCHEN)) __result *= g.staffSpeed.Value;
    }
    private static void MakeTime(AppData __instance, ref int __result) {
        if (__result > 1 && Live is { } g && g.makeSpeed.Enabled && g.Owns(__instance)) __result = Math.Max(1, __result / g.makeSpeed.Value);
    }
    private static void RequestPoints(Human __instance, ref int __0) {
        if (__0 > 0 && Live is { } g && g.requestPoint.Enabled && __instance.type_ == Human.TYPE_CUSTOMER &&
            AppData.GetInstance() is { } app && g.Owns(__instance, app)) __0 = Scale(__0, g.requestPoint);
    }
    private static void Satisfaction(Human __instance, ref int __0) {
        if (__0 > 0 && Live is { } g && g.satisfaction.Enabled && __instance.type_ == Human.TYPE_CUSTOMER &&
            AppData.GetInstance() is { } app && g.Owns(__instance, app)) __0 = Scale(__0, g.satisfaction);
    }
    private static void TrainingCost(ClerkData __instance, ref int __result) {
        if (__result > 0 && Live is { } g && g.freeTraining.Enabled && AppData.GetInstance() is { } app && g.Owns(__instance, app)) __result = 0;
    }
    private static void HallCost(AppData __instance, ref int __result) { if (__result > 0 && Live is { } g && g.freeHall.Enabled && g.Owns(__instance)) __result = 0; }
    private static void KitchenCost(AppData __instance, ref int __result) { if (__result > 0 && Live is { } g && g.freeKitchen.Enabled && g.Owns(__instance)) __result = 0; }
}

