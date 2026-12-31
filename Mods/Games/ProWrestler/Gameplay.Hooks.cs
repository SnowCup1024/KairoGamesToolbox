using data;
using game;
using main;
using GameForm = form.GameForm;

namespace KairoMods;

internal sealed partial class Gameplay
{
    public override long Current(Option option) => Ready && option == setMoney &&
        AppData.GetInstance() is { } app && Owns(app) && app.save_?.lngs is { } balance &&
        AppData.SAVEL_MONEY >= 0 && AppData.SAVEL_MONEY < balance.Length
            ? balance[AppData.SAVEL_MONEY]
            : 0;

    public override long Maximum(Option option) => option == setMoney ? MoneyLimit : 0;

    public override string Preview(Option action) => "";

    public override string Execute(Option action, long? amount)
    {
        if (!Cheats || !Ready || !action.Available || action != setMoney ||
            BaseScreen() != nameof(GameForm) || AppData.GetInstance() is not { } app ||
            !Owns(app) || app.save_?.lngs is not { } balance ||
            AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= balance.Length)
            return "当前摔跤经营会话不可用";
        if (amount is not long value || value < 0 || value > MoneyLimit)
            return "金额超出上限";

        balance[AppData.SAVEL_MONEY] = value;
        Balance = value;
        return $"当前资金   {value:N0}";
    }

    private static int Scale(int amount, Option option)
    {
        if (amount <= 0 || !option.Enabled) return amount;
        return (int)Math.Min(int.MaxValue / 2L, (long)amount * option.Value);
    }

    private static void AddMoney(AppData __instance, ref long __0)
    {
        if (Live is not { } g || !g.Owns(__instance)) return;
        if (__0 <= 0 || !g.income.Enabled || __instance.save_?.lngs is not { } balance ||
            AppData.SAVEL_MONEY < 0 || AppData.SAVEL_MONEY >= balance.Length) return;

        long current = balance[AppData.SAVEL_MONEY];
        if (current < 0 || current > MoneyLimit) return;
        long room = MoneyLimit - current;
        if (room <= __0) return;
        __0 = __0 > room / g.income.Value ? room : __0 * g.income.Value;
    }

    private static void SubMoney(AppData __instance, ref int __0)
    {
        if (__0 > 0 && Live is { } g && g.Owns(__instance) && g.keepMoney.Enabled) __0 = 0;
    }

    private static void TrainingCost(TrainingData __instance, ref int __result)
    {
        if (__result > 0 && Live is { } g && g.freeTraining.Enabled && OwnsTraining(__instance, g))
            __result = 0;
    }

    private static void AddParameter(CharacterData __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.parameter.Enabled && OwnsCharacter(__instance, g))
            __1 = Scale(__1, g.parameter);
    }

    private static void AddExperience(CharacterData __instance, ref int __0)
    {
        if (Live is { } g && g.experience.Enabled && OwnsCharacter(__instance, g))
            __0 = Scale(__0, g.experience);
    }

    private static void AddSkillExperience(CharacterData __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.skill.Enabled && OwnsCharacter(__instance, g))
            __1 = Scale(__1, g.skill);
    }

    private static void AddAttackExperience(CharacterData __instance, int __0, ref int __1)
    {
        if (Live is { } g && g.skill.Enabled && OwnsCharacter(__instance, g))
            __1 = Scale(__1, g.skill);
    }

    private static void AddPopularity(CharacterData __instance, ref int __0)
    {
        if (Live is { } g && g.popularity.Enabled && OwnsCharacter(__instance, g))
            __0 = Scale(__0, g.popularity);
    }

    private static void AddVoltage(MatchManager __instance, ref int __0)
    {
        if (Live is { } g && g.voltage.Enabled && g.Owns(AppData.GetInstance()))
            __0 = Scale(__0, g.voltage);
    }
}
