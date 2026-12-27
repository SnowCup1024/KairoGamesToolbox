using data;
using form;
using game;
using HarmonyLib;
using main;

namespace KairoMods;

internal sealed partial class Gameplay
{
    [ThreadStatic] private static int buildingDepth, investDepth, progressDepth, inventoryDepth;

    public override string Preview(Option action) =>
        action == fillItems ? $"每种补至 {ItemLimit} 件" : "";

    public override long Current(Option option) => Ready && AppData.GetInstance() is { } app &&
        Owns(app) && app.save_?.lngs is { } balance ? balance[AppData.SAVEL_MONEY] : 0;

    public override long Maximum(Option option) => MoneyLimit;

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app) || slot != AppData.currentSaveSlot_)
            return "当前经营会话不可用";

        if (action == setMoney)
        {
            if (amount is not long value || value < 0 || value > MoneyLimit)
                return "金额超出上限";
            app.save_.lngs[AppData.SAVEL_MONEY] = value;
            Balance = value;
            return $"当前金钱   {value:N0}";
        }

        if (action != fillItems || app.itemData_ is not { } list) return "道具列表不可用";
        int changed = 0;
        for (int i = 0; i < list.Length; i++)
        {
            var item = list[i];
            if (!OrdinaryItem(item) || item.have_ <= 0 || item.have_ >= ItemLimit) continue;
            item.have_ = ItemLimit;
            changed++;
        }
        return changed > 0 ? $"已补充 {changed} 种道具" : "没有需要补充的已有道具";
    }

    private static int Gain(int current, Option? option, int ceiling = 1_000_000)
    {
        if (current <= 0 || option?.Enabled != true || current >= ceiling) return current;
        return (int)Math.Min(ceiling, (long)current * option.Value);
    }

    private static void AddMoney(AppData __instance, ref int __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 < 0 && g.keepMoney.Enabled) { __0 = 0; return; }
        if (__0 <= 0 || !g.income.Enabled) return;
        long current = __instance.save_.lngs[AppData.SAVEL_MONEY];
        if (current > MoneyLimit) return;
        long available = MoneyLimit - Math.Max(0, current);
        if (available > __0)
            __0 = Gain(__0, g.income, (int)Math.Min(int.MaxValue, available));
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.Owns(__instance)) return;
        if (g.keepMoney.Enabled || (investDepth > 0 && g.freeInvest.Enabled) ||
            (buildingDepth > 0 && investDepth == 0 && progressDepth == 0 && g.freeBuild.Enabled))
            __0 = 0;
    }

    private static void BeginBuild(GameForm __instance, out bool __state)
    {
        __state = Live?.freeBuild.Enabled == true &&
            (__instance.state_ == GameForm.STATE_BUILD || __instance.state_ == GameForm.STATE_BUILD_ROAD);
        if (__state) buildingDepth++;
    }

    private static void EndBuild(bool __state) { if (__state) buildingDepth--; }
    private static void BeginInvest() => investDepth++;
    private static void EndInvest() => investDepth--;
    private static void BeginProgress() => progressDepth++;
    private static void EndProgress() => progressDepth--;

    private static void Upkeep(AppData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeUpkeep.Enabled && g.Owns(__instance))
            __result = 0;
    }

    private static void ItemCost(ItemData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeItems.Enabled && g.Owns(ItemData.apdat_))
            __result = 0;
    }

    private static void Build(Building __instance)
    {
        // A positive wait is decremented by Building.Update, which then invokes BuildEnd.
        if (Live is { } g && g.fastBuild.Enabled && g.Owns(Building.apdat_) &&
            __instance.buildWait_ > 1 && __instance.buildMaxWait_ > 0)
            __instance.buildWait_ = 1;
    }

    private static void Satisfaction(Human __instance, ref int __result)
    {
        if (__result <= 0 || Live is not { } g || !g.satisfaction.Enabled || !g.Owns(Human.apdat_))
            return;
        if (__instance.GetCharacter() is { } c)
            __result = Gain(__result, g.satisfaction, c.GetSatisfactionMax());
    }

    private static void Estimation(Human __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.estimation.Enabled || !g.Owns(Human.apdat_))
            return;
        // The engine resets this counter once it reaches the current promotion threshold.
        // Prevent a boosted award from crossing several thresholds in one step.
        if (__instance.GetCharacter() is { } c && c.estimation_ >= 0)
            __0 = Gain(__0, g.estimation, c.GetEstimationMax() - c.estimation_);
    }

    private static void Guide(GuideBookData __instance, ref int __2)
    {
        if (Live is { } g && g.guide.Enabled && g.Owns(GuideBookData.apdat_))
            __2 = Gain(__2, g.guide);
    }

    private static void Walk(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } g || !g.Owns(Human.apdat_)) return;
        var option = __instance.type_ == Human.TYPE_WORKER ? g.worker :
            __instance.type_ == Human.TYPE_CUSTOMER ? g.customer : null;
        if (option?.Enabled == true) __result *= option.Value;
    }

    private static bool OrdinaryItem(ItemData? item) => item != null &&
        item.state_ == ItemData.STATE_FINDED &&
        !item.Check(ItemData.FLAG_UNIQUE) && !item.Check(ItemData.FLAG_INFINITY);

    // The game's internal IL2CPP code directly writes ItemData.have_. Observe the
    // inventory only around the game operation instead of hooking generated CLR setters.
    private sealed record InventoryState(Gameplay Game, int Session, (IntPtr Pointer, int Count)[]? Before);

    private void InventoryScopes()
    {
        var affected = new[] { keepItems, items };
        try
        {
            var methods = AccessTools.GetDeclaredMethods(typeof(AppData))
                .Where(m => m.Name == "ExecuteScript")
                .Append(AccessTools.Method(typeof(SubForm), "Update2"))
                .ToArray();
            foreach (var method in methods)
                hooks.Patch(method,
                    prefix: new HarmonyMethod(typeof(Gameplay), nameof(BeginInventory)),
                    finalizer: new HarmonyMethod(typeof(Gameplay), nameof(EndInventory)));
        }
        catch (Exception ex)
        {
            foreach (var item in affected) item.Available = false;
            warn($"道具操作不可用：{ex}");
        }
    }

    private static void BeginInventory(out InventoryState? __state)
    {
        __state = null;
        if (Live is not { } g || (!g.keepItems.Enabled && !g.items.Enabled)) return;
        if (inventoryDepth > 0)
        {
            __state = new InventoryState(g, g.Session, null);
            inventoryDepth++;
            return;
        }
        if (AppData.GetInstance() is not { } app || !g.Owns(app) || app.itemData_ is not { } list) return;
        var snapshot = new (IntPtr Pointer, int Count)[list.Length];
        for (int i = 0; i < snapshot.Length; i++)
        {
            var item = list[i];
            if (OrdinaryItem(item) && item.have_ >= 0)
                snapshot[i] = (item.Pointer, item.have_);
        }
        __state = new InventoryState(g, g.Session, snapshot);
        inventoryDepth++;
    }

    private static void EndInventory(InventoryState? __state, Exception? __exception)
    {
        if (__state == null) return;
        inventoryDepth--;
        if (__exception != null || __state.Before is not { } before || Live is not { } g ||
            g != __state.Game || g.Session != __state.Session ||
            AppData.GetInstance() is not { } app || !g.Owns(app) ||
            app.itemData_ is not { } list || list.Length != before.Length) return;

        for (int i = 0; i < before.Length; i++)
        {
            var item = list[i];
            if (!OrdinaryItem(item) || before[i].Pointer != item.Pointer) continue;
            int old = before[i].Count, current = item.have_;
            if (current < 0) continue;
            if (current < old && g.keepItems.Enabled)
                item.have_ = old;
            else if (current > old && current < ItemLimit && g.items.Enabled)
                item.have_ = old + Gain(current - old, g.items, ItemLimit - old);
        }
    }
}

