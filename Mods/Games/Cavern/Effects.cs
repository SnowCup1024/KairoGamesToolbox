using engine.ecs;
using game.ecs;
using game.map;
using main;
using GameForm = global::form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static int Gain(int amount, int current, int limit, Option option)
    {
        if (amount <= 0 || !option.Enabled || current < 0 || limit <= current) return amount;
        long room = (long)limit - current;
        return (int)Math.Min(room, (long)amount * option.Value);
    }

    private static void AddMoney(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || settingMoney || Live is not { } g || !g.Owns(__instance) || !g.income.Enabled)
            return;
        __0 = Gain(__0, __instance.GetMoney(), __instance.GetMoneyLimit(), g.income);
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && !settingMoney && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled)
            __0 = 0;
    }

    private static void AddMaterial(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || settingMaterial || Live is not { } g || !g.Owns(__instance) || !g.material.Enabled)
            return;
        __0 = Gain(__0, __instance.TotalMaterialStock(), __instance.GetMaterialStockLimit(), g.material);
    }

    private static void SubMaterial(AppData __instance, ref int __0)
    {
        if (__0 > 0 && !settingMaterial && Live is { } g && g.Owns(__instance) && g.keepMaterial.Enabled)
            __0 = 0;
    }

    private static bool CheckStamina(AppData __instance, int __0, bool __1, ref bool __result)
    {
        if (Live is { } g && g.Owns(__instance) && g.keepStamina.Enabled)
        {
            __result = true;
            return false;
        }
        return true;
    }

    private static void UseStamina(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepStamina.Enabled)
            __0 = 0;
    }

    private static void RecoverStamina(AppData __instance, ref int __0)
    {
        if (__0 <= 0 || Live is not { } g || !g.Owns(__instance) || !g.stamina.Enabled ||
            __instance.save_?.ints is not { } values) return;
        int currentIndex = AppData.SAVEI_STAMINA;
        int limitIndex = AppData.SAVEI_MAX_STAMINA;
        if (currentIndex < 0 || currentIndex >= values.Length || limitIndex < 0 || limitIndex >= values.Length)
            return;
        __0 = Gain(__0, values[currentIndex], values[limitIndex], g.stamina);
    }

    private static Option? ExpOption(Gameplay g, Entity entity)
    {
        if (entity.TryGet<Chara>(out var chara) && !chara.IsMaxLevel) return g.adventurerExp;
        if (entity.TryGet<Monster>(out var monster) && monster.IsFriend() && !monster.IsMaxLevel)
            return g.monsterExp;
        return null;
    }

    private static void AddExp(Entity __0, ref int __1)
    {
        if (__1 <= 0 || Live is not { } g || ExpOption(g, __0) is not { Enabled: true } option)
            return;
        __1 = (int)Math.Min(int.MaxValue / 2L, (long)__1 * option.Value);
    }

    private static void MoveSpeed(Chara __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.moveSpeed.Enabled)
            __result = (int)Math.Min(int.MaxValue / 2L, (long)__result * g.moveSpeed.Value);
    }

    private static bool IsFriendly(Entity entity) =>
        entity.TryGet<Chara>(out _) ||
        (entity.TryGet<Monster>(out var monster) && monster.IsFriend());

    private static bool IsHostile(Entity entity) =>
        entity.TryGet<Enemy>(out _) ||
        (entity.TryGet<Monster>(out var monster) && monster.IsEnemy());

    private static void TakeDamage(Entity __0, Entity __1, ref int __3)
    {
        if (__3 <= 0 || Live is not { } g) return;
        if (g.noDamage.Enabled && IsFriendly(__1))
        {
            __3 = 0;
            return;
        }
        if (g.damage.Enabled && IsFriendly(__0) && IsHostile(__1))
            __3 = (int)Math.Min(int.MaxValue / 2L, (long)__3 * g.damage.Value);
    }

    private static void Build(Construction __instance)
    {
        if (Live?.fastBuild.Enabled == true && __instance.remainingFrame_ > 1)
            __instance.remainingFrame_ = 1;
    }

    public override long Current(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        if (option == setMoney) return app.GetMoney();
        if (option == fillMaterials) return app.TotalMaterialStock();
        if (option == restoreStamina && app.save_?.ints is { } values)
        {
            int index = AppData.SAVEI_STAMINA;
            return index >= 0 && index < values.Length ? values[index] : 0;
        }
        return Balance;
    }

    public override long Maximum(Option option)
    {
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app)) return 0;
        return option == setMoney ? Math.Max(0, app.GetMoneyLimit()) :
            option == fillMaterials ? Math.Max(0, app.GetMaterialStockLimit()) :
            option == restoreStamina && app.save_?.ints is { } values &&
                AppData.SAVEI_MAX_STAMINA >= 0 && AppData.SAVEI_MAX_STAMINA < values.Length
                ? Math.Max(0, values[AppData.SAVEI_MAX_STAMINA]) : 0;
    }

    public override string Preview(Option action) => action == fillMaterials
        ? "补至当前材料上限" : action == restoreStamina ? "恢复至当前体力上限" : "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || BaseScreen() != nameof(GameForm) ||
            AppData.GetInstance() is not { } app || !Owns(app))
            return "当前洞窟会话不可用";

        if (action == setMoney)
        {
            int limit = Math.Max(0, app.GetMoneyLimit());
            if (amount is not long value || value < 0 || value > limit)
                return "金额超出当前上限";
            int delta = (int)value - app.GetMoney();
            settingMoney = true;
            try
            {
                if (delta > 0) app.AddMoney(delta);
                else if (delta < 0) app.SubMoney(-delta);
            }
            finally { settingMoney = false; }
            Balance = app.GetMoney();
            return $"当前金钱   {Balance:N0}";
        }

        if (action == fillMaterials)
        {
            int current = app.TotalMaterialStock();
            int limit = Math.Max(0, app.GetMaterialStockLimit());
            if (current >= limit) return "材料已达到库存上限";
            settingMaterial = true;
            try { app.AddMaterial(limit - current); }
            finally { settingMaterial = false; }
            return $"材料   {app.TotalMaterialStock():N0}/{limit:N0}";
        }

        if (action == restoreStamina)
        {
            AppData.FullRecoverStamina();
            return "体力已恢复";
        }

        return "当前操作不可用";
    }
}
