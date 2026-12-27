using data;
using form;
using game;
using HarmonyLib;
using kairo.unity.ui;
using main;
using Steamworks;
using Trophy = kairo.unity.util.Trophy;
using static KairoMods.ControlKind;

namespace KairoMods;

internal sealed partial class Gameplay : Controls
{
    private static Option Boost(string name, int normal = 1, int max = 100) =>
        new(name, $"{name} · 输入 1 至 {max} 倍", Factor, max) { NormalMax = normal };
    private static Option Toggle(string name, string hint) => new(name, hint, Switch);

    private sealed class Resource(string name, int normal, long max)
    {
        public readonly Option Keep = Toggle(name + "不减", "保留现有余额，仍需满足交易条件");
        public readonly Option Gain = Boost(name + "获得", normal);
        public readonly Option Set = new("设置" + name, "输入新数值", Amount);
        public readonly long Maximum = max;
    }

    private readonly Resource cash = new("金钱", 2, 999_999_999), monsterPoint = new("魔物点数", 2, 9999),
        diamond = new("钻石", 1, 9999), medals = new("奖牌", 1, 9999);
    private readonly Option items = Boost("道具获得", 2), keepItems = Toggle("道具不减", "保留普通消耗道具");
    private readonly Option equipment = Boost("装备获得"), keepEquipment = Toggle("装备不减", "保留武器、防具和饰品库存");
    private readonly Option facilities = Boost("设施获得"), keepFacilities = Toggle("设施不减", "建造时保留设施库存");
    private readonly Option monsterExp = Boost("魔物经验", 2), humanExp = Boost("角色经验", 2),
        walk = Boost("我方移速", 3, 5), mental = Boost("满意度与干劲", 2), heal = Boost("生命恢复", 1, 10);
    private readonly Option keepMental = Toggle("心情不减", "保留我方魔物与角色的心情及干劲");
    private readonly Option health = Toggle("生命不减", "免除我方单位的战斗伤害"),
        status = Toggle("异常状态免疫", "我方单位抵抗战斗异常状态");
    private readonly Option damage = Boost("战斗伤害"), trapDamage = Boost("陷阱伤害"), charge = Boost("战斗准备速度", 1, 5);
    private readonly Option freeBuild = Toggle("免费建造", "免除设施、道路及拆除的金钱费用"),
        build = Toggle("快速建造", "正常建造过程快速完成"),
        freeQuest = Toggle("免费探索", "免除探索的金钱或点数消耗"),
        freeTrap = Toggle("免费强化陷阱", "免除陷阱开发消耗");
    private readonly Option popularity = Boost("人气获得", 2), reputation = Boost("角色声望", 2);
    private readonly Option keepPopularity = Toggle("人气不减", "阻止人气值下降"),
        keepDanger = Toggle("危险度不增加", "阻止危险度的正向积累，可能影响入侵事件");
    private readonly Option gear = Boost("游戏速率", 1, 5);

    public override Group Normal { get; }
    public override Group[] Groups { get; }
    private readonly Harmony hooks;
    private readonly Action<string> warn;
    private readonly Resource[] resources;
    private readonly HashSet<string> installedGuards = new();
    private bool prepared, installed, failed;
    private AppData? owner;
    private UserData? user;
    private GameForm? gameForm;
    private int slot;
    private static Gameplay? active, guarded;
    private static Gameplay? Live => active is { Ready: true } g ? g : null;

    public Gameplay(Harmony hooks, Action<string> warn)
    {
        this.hooks = hooks;
        this.warn = warn;
        resources = [cash, monsterPoint, diamond, medals];
        Normal = new("", cash.Gain, monsterPoint.Gain, items, monsterExp, humanExp, mental, walk, popularity, reputation)
            { ShowZoom = true };
        Groups = [
            new("资金与点数", cash.Keep, cash.Gain, cash.Set, monsterPoint.Keep, monsterPoint.Gain, monsterPoint.Set,
                diamond.Keep, diamond.Gain, diamond.Set, medals.Keep, medals.Gain, medals.Set),
            new("道具与装备", keepItems, items, keepEquipment, equipment, keepFacilities, facilities),
            new("角色与成长", monsterExp, humanExp, walk, keepMental, mental, heal),
            new("战斗与陷阱", health, damage, status, charge, trapDamage),
            new("建造与探索", freeBuild, build, freeQuest, freeTrap),
            new("人气与声望", keepPopularity, popularity, reputation, keepDanger),
            new("速率与缩放", gear) { ShowZoom = true }
        ];
        SetCheats(false);
    }

    private void Bind(Type type, string method, string patch, bool post, params Option[] affected)
    {
        try
        {
            var original = AccessTools.Method(type, method) ?? throw new MissingMethodException(type.FullName, method);
            var handler = new HarmonyMethod(typeof(Gameplay), patch);
            hooks.Patch(original, prefix: post ? null : handler, postfix: post ? handler : null);
        }
        catch (Exception ex)
        {
            foreach (var item in affected) item.Available = false;
            warn($"{type.Name}.{method} 不可用：{ex}");
        }
    }

    // Restore the achievement choice at plugin load, before loading or creating a game.
    protected override bool EnsureSteamGuard()
    {
        guarded = this;
        bool complete = true;
        Protect(typeof(SteamUserStats), nameof(SteamUserStats.SetAchievement));
        Protect(typeof(SteamUserStats), nameof(SteamUserStats.IndicateAchievementProgress));
        Protect(typeof(SteamUserStats), nameof(SteamUserStats.StoreStats));
        Protect(typeof(Trophy), nameof(Trophy.Unlock));
        return complete;

        void Protect(Type type, string name)
        {
            if (installedGuards.Contains(name)) return;
            try
            {
                hooks.Patch(AccessTools.Method(type, name),
                    prefix: new HarmonyMethod(typeof(Gameplay), nameof(CanSend)));
                installedGuards.Add(name);
            }
            catch (Exception ex)
            {
                complete = false;
                warn($"Steam 成就拦截失败 {type.Name}.{name}：{ex}");
            }
        }
    }

    private static bool CanSend() => guarded?.BlockSteam != true;

    private static string? BaseScreen()
    {
        var manager = IApplication.GetCurrentApp()?.GetFormManager();
        if (manager == null) return null;
        for (int i = manager.GetFormsNum() - 1; i >= 0; i--)
        {
            var screen = manager.GetForm(i);
            if (screen is GameForm) return nameof(GameForm);
            if (screen is TitleForm) return nameof(TitleForm);
        }
        return null;
    }

    public override void Prepare()
    {
        if (prepared || BaseScreen() == null) return;
        prepared = true;
        Bind(typeof(AppData), nameof(AppData.Is_openHighSpeed), nameof(Unlock), true);
    }

    private static void Unlock(ref bool __result) => __result = true;
    public static void Detach()
    {
        Leave();
        active = null;
    }

    private static void Leave()
    {
        if (active is not { } g) return;
        g.Ready = false;
        g.Session++;
        g.Reset();
        g.owner = null;
        g.user = null;
        g.gameForm = null;
    }

    public override void Refresh()
    {
        try
        {
            var app = BaseScreen() == nameof(GameForm) ? AppData.GetInstance() : null;
            var currentUser = app?.frmGame_ != null ? UserData.GetInstance() : null;
            if (app?.save_?.lngs is not { Length: > 0 } || currentUser?.researchPoint_ is not { Length: >= 2 } ||
                app.frmGame_ == null)
            {
                if (Ready) Leave();
                Status = "进入魔王城主画面后可用";
                return;
            }
            if (!installed)
            {
                active = this;
                Install();
                installed = true;
            }
            if (!ReferenceEquals(owner, app) || !ReferenceEquals(user, currentUser) ||
                !ReferenceEquals(gameForm, app.frmGame_) || slot != AppData.currentSaveSlot_)
            {
                Reset();
                Session++;
                owner = app;
                user = currentUser;
                gameForm = app.frmGame_;
                slot = AppData.currentSaveSlot_;
            }
            Balance = app.save_.lngs[AppData.SAVEL_MONEY];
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
        Bind(typeof(AppData), nameof(AppData.LoadGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(AppData), nameof(AppData.NewGame), nameof(Leave), false, Items.ToArray());
        Bind(typeof(TitleForm), nameof(TitleForm.Init), nameof(Leave), false);
        Bind(typeof(kairo.unity.form.FormManagerBase), "GetTargetFps", nameof(FrameRate), true, gear);
        Bind(typeof(AppData), nameof(AppData.Add_money), nameof(AddMoney), false, cash.Gain, cash.Keep);
        Bind(typeof(AppData), nameof(AppData.Sub_money), nameof(SubMoney), false, cash.Keep);
        Bind(typeof(UserData), nameof(UserData.Add_researchPoint), nameof(AddPoints), false,
            monsterPoint.Gain, monsterPoint.Keep, diamond.Gain, diamond.Keep);
        Bind(typeof(UserData), nameof(UserData.Sub_researchPoint), nameof(SubPoints), false,
            monsterPoint.Keep, diamond.Keep);
        Bind(typeof(ItemData), nameof(ItemData.Add_haveNum), nameof(ItemCount), false, items, keepItems, medals.Gain, medals.Keep);
        foreach (var type in new[] { typeof(WeaponData), typeof(ArmourData), typeof(AccessoryData) })
            Bind(type, "Add_haveNum", nameof(EquipmentCount), false, equipment, keepEquipment);
        Bind(typeof(TenantData), nameof(TenantData.Add_haveNum), nameof(FacilityCount), false, facilities, keepFacilities);
        Bind(typeof(MonsterObjData), nameof(MonsterObjData.Add_exp), nameof(MonsterExperience), false, monsterExp);
        Bind(typeof(CharacterObjData), nameof(CharacterObjData.Add_exp), nameof(HumanExperience), false, humanExp);
        Bind(typeof(Character2), nameof(Character2.Get_baseMoveSpeed), nameof(Walk), true, walk);
        Bind(typeof(MonsterObjData), nameof(MonsterObjData.Add_mentalValue), nameof(MonsterMental), false, mental, keepMental);
        Bind(typeof(CharacterObjData), nameof(CharacterObjData.Add_mentalValue), nameof(HumanMental), false, mental, keepMental);
        Bind(typeof(Character2), nameof(Character2.Add_damage), nameof(Damage), false, health, damage);
        Bind(typeof(Character2), nameof(Character2.Start_powerBar), nameof(PowerBar), false, health);
        Bind(typeof(Character2), nameof(Character2.Add_Recover), nameof(Heal), false, heal);
        Bind(typeof(Character2), nameof(Character2.Is_statusGuard), nameof(StatusGuard), true, status);
        Bind(typeof(Character2), nameof(Character2.Set_chargeTime), nameof(Charge), false, charge);
        Bind(typeof(Tenant), nameof(Tenant.Get_trapDamage), nameof(TrapDamage), true, trapDamage);
        Bind(typeof(GameForm), nameof(GameForm.Get_buildCost), nameof(FreeBuild), true, freeBuild);
        Bind(typeof(Tenant), "Update_state_build", nameof(FastBuild), false, build);
        Bind(typeof(QuestData), nameof(QuestData.Get_questCost), nameof(FreeQuest), true, freeQuest);
        try
        {
            hooks.Patch(AccessTools.Method(typeof(TenantData), nameof(TenantData.Get_trapDevelCost), Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(Gameplay), nameof(FreeTrap)));
        }
        catch (Exception ex) { freeTrap.Available = false; warn(ex.ToString()); }
        Bind(typeof(UserData), nameof(UserData.Add_townPopularPoint), nameof(Popularity), false, popularity, keepPopularity);
        Bind(typeof(UserData), nameof(UserData.Add_reputation_chara), nameof(Reputation), false, reputation);
        Bind(typeof(UserData), nameof(UserData.Add_dangerPoint), nameof(Danger), false, keepDanger);
    }
}
