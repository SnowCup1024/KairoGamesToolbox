using data;
using form;
using game;
using map;
using savedata;
using ui;

namespace KairoMods;

internal sealed partial class Gameplay
{
    private static long Gain(long amount, Option option)
    {
        if (amount <= 0 || !option.Enabled) return amount;
        return amount > long.MaxValue / option.Value ? long.MaxValue : amount * option.Value;
    }

    public override long Current(Option option)
    {
        if (option == fans) return 1;
        if (!Ready || AppData.GetInstance() is not { } app || !Owns(app) || app.save_?.lngs is not { } values)
            return 0;
        if (option == money.Set) return values[SaveData.SAVEL_MONEY];
        if (option == points.Set) return values[SaveData.SAVEL_POINT];
        return Balance;
    }

    public override long Maximum(Option option) => option == fans ? FanLimit : BalanceLimit;

    public override string Preview(Option action) => action == fans
        ? "通过游戏原生流程增加粉丝数"
        : "修改会写入当前游戏存档";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || AppData.GetInstance() is not { } app || !Owns(app) ||
            BaseScreen() != nameof(GameForm) || app.save_?.lngs is not { } values)
            return "当前冰场存档不可用";

        if (action == money.Set || action == points.Set)
        {
            if (amount is not long value || value < 0 || value > BalanceLimit) return "余额超出上限";
            int index = action == money.Set ? SaveData.SAVEL_MONEY : SaveData.SAVEL_POINT;
            values[index] = value;
            Balance = values[SaveData.SAVEL_MONEY];
            return action == money.Set ? $"当前金钱 {value:N0}" : $"当前点数 {value:N0}";
        }

        if (action == fans)
        {
            if (amount is not long value || value < 1 || value > FanLimit) return "粉丝数量超出上限";
            app.PlusFollowerNum((int)value);
            return $"已增加 {value:N0} 名粉丝";
        }
        return "当前操作不可用";
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } game && game.Owns(__instance)) __0 = Gain(__0, game.money.Gain);
    }

    private static void SubMoney(AppData __instance, ref long __0)
    {
        if (__0 <= 0 || Live is not { } game || !game.Owns(__instance)) return;
        if (game.money.Keep.Enabled ||
            (buildDepth > 0 && game.freeBuild.Enabled) ||
            (hireDepth > 0 && game.freeHire.Enabled) ||
            (studyDepth > 0 && game.freeStudy.Enabled) ||
            (trainingDepth > 0 && game.freeTraining.Enabled) ||
            (contestDepth > 0 && game.freeContest.Enabled))
            __0 = 0;
    }

    private static bool CheckMoney(AppData __instance, ref bool __result)
    {
        if (Live is not { } game || !game.Owns(__instance)) return true;
        if ((buildDepth > 0 && game.freeBuild.Enabled) ||
            (hireDepth > 0 && game.freeHire.Enabled) ||
            (studyDepth > 0 && game.freeStudy.Enabled) ||
            (trainingDepth > 0 && game.freeTraining.Enabled) ||
            (contestDepth > 0 && game.freeContest.Enabled))
        {
            __result = true;
            return false;
        }
        return true;
    }

    private static void AddPoint(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } game && game.Owns(__instance)) __0 = Gain(__0, game.points.Gain);
    }

    private static void SubPoint(AppData __instance, ref long __0)
    {
        if (__0 > 0 && Live is { } game && game.Owns(__instance) &&
            (game.points.Keep.Enabled || (techniqueDepth > 0 && game.freeTechnique.Enabled)))
            __0 = 0;
    }

    private static bool CheckPoint(AppData __instance, ref bool __result)
    {
        if (Live is { } game && game.Owns(__instance) && techniqueDepth > 0 && game.freeTechnique.Enabled)
        {
            __result = true;
            return false;
        }
        return true;
    }

    private static void MoveSpeed(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } game || !game.Owns(AppData.GetInstance())) return;
        if (__instance.type_ == Human.TYPE_CLERK && game.workerSpeed.Enabled)
            __result *= game.workerSpeed.Value;
    }

    private static void SkateSpeed(Human __instance, ref float __result)
    {
        if (__result <= 0 || Live is not { } game || !game.Owns(AppData.GetInstance()) ||
            !__instance.isSkate_ || !game.skateSpeed.Enabled) return;
        __result *= game.skateSpeed.Value;
    }

    private static void RecoverStamina(Human __instance, ref float __0)
    {
        if (__0 <= 0 || Live is not { } game || !game.Owns(AppData.GetInstance()) ||
            !game.staminaRecovery.Enabled) return;
        __0 *= game.staminaRecovery.Value;
    }

    private static void ContestStamina(SkateIceShowEvent __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } game && AppData.GetInstance() is { } app && game.Owns(app) &&
            game.contestStamina.Enabled)
            __0 = 0;
    }

    private static void ContestScore(SkateIceShowEvent __instance, int __0, int __1, ref int __2)
    {
        if (__2 > 0 && Live is { } game && AppData.GetInstance() is { } app && game.Owns(app) &&
            game.contestScore.Enabled)
            __2 = __2 > int.MaxValue / game.contestScore.Value
                ? int.MaxValue
                : __2 * game.contestScore.Value;
    }
}
