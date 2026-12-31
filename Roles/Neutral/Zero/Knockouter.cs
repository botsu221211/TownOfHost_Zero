using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// ノックアウター / Knockouter (TOH_Zero オリジナル・ファントム置き換えのニュートラル)
///   ペット = グローブを出す・しまう (グローブはダミーで両手に赤い丸)
///   キル (グローブあり) = パンチ。倒さずに HP を 10 削る (HP はクルー 100・人外 150。本人と相手だけに数字で見える)。
///       殴られた人は少し後ろへ下がり、ノックアウターは同じだけ前へ出る (壁があれば下がらない)。
///       ラウンドの最初のキルクールが明けたら、そのラウンドはずっと連打できる
///   キル (グローブなし) = 不意打ち。クルーは一撃、人外だと失敗して自滅する
///   HP を削り切る・不意打ちで倒すと、全員の画面に大きく赤い「K.O.」
///   体力 (100) はパンチ 5・強いパンチ 25 で減る (20 発で空)。グローブをしまっていると速く戻る
///   ファントム = 技 (今出せる技は本人の名前の横に出る):
///     グローブあり・一番近い人が 1.8 以内 → 百烈パンチ (体力 50 以上・全部使う。確定 K.O.)
///     グローブあり・4.5 以内 → ワープパンチ (相手の目の前へ飛んで 50 ダメージ・体力 25)
///     グローブあり・それより遠いが見えている → グローブ投げ (50 ダメージ・体力 25)
///     グローブなし・誰か見えている → 必殺 (1 試合 1 回。見えている人を全員止めて順に殴り、最後に全員 K.O.)。使った後は技は出せない
///   勝ち: 自分以外の全員が死ぬ。生きている間は、ほかの陣営は人数では勝てない
/// </summary>
public sealed class Knockouter : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Knockouter),
            player => new Knockouter(player),
            CustomRoles.Knockouter,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 2900,
            SetupOptionItem,
            "ノックアウター",
            "#ff5a1f",
            isDesyncImpostor: true
        );
    public Knockouter(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        stamina = StaminaMax;
        Instances.Add(this);
        if (Instances.Count == 1)
        {
            CustomRoleManager.MarkOthers.Add(GetMarkOthers);
            CustomRoleManager.SuffixOthers.Add(GetSuffixOthers);
        }
    }
    public override void OnDestroy()
    {
        foreach (var g in gloveObj) g?.Despawn();
        Instances.Remove(this);
        if (Instances.Count == 0)
        {
            CustomRoleManager.MarkOthers.Remove(GetMarkOthers);
            CustomRoleManager.SuffixOthers.Remove(GetSuffixOthers);
        }
    }

    private static OptionItem OptionFirstCooldown;
    private static OptionItem OptionPunchDamage, OptionStrongDamage, OptionCrewHp, OptionOtherHp;
    private static OptionItem OptionPunchCost, OptionStrongCost, OptionRushMinStamina, OptionRegenStowed, OptionRegenGloved;
    private static OptionItem OptionPushStep, OptionStrongPush, OptionRushRange, OptionWarpRange;
    private static OptionItem OptionCanRush, OptionCanWarp, OptionCanThrow, OptionCanUlt;
    private static OptionItem OptionCanSneak, OptionSneakMissSuicide;
    enum OptionName
    {
        KnockouterFirstCooldown,
        KnockouterPunchDamage, KnockouterStrongDamage, KnockouterCrewHp, KnockouterOtherHp,
        KnockouterPunchCost, KnockouterStrongCost, KnockouterRushMinStamina, KnockouterRegenStowed, KnockouterRegenGloved,
        KnockouterPushStep, KnockouterStrongPush, KnockouterRushRange, KnockouterWarpRange,
        KnockouterCanRush, KnockouterCanWarp, KnockouterCanThrow, KnockouterCanUlt,
        KnockouterCanSneak, KnockouterSneakMissSuicide,
    }
    private static void SetupOptionItem()
    {
        OptionFirstCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.KnockouterFirstCooldown, new(2.5f, 60f, 2.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        // HP とダメージ
        OptionPunchDamage = IntegerOptionItem.Create(RoleInfo, 11, OptionName.KnockouterPunchDamage, new(5, 100, 5), 10, false);
        OptionStrongDamage = IntegerOptionItem.Create(RoleInfo, 12, OptionName.KnockouterStrongDamage, new(10, 300, 10), 50, false);
        OptionCrewHp = IntegerOptionItem.Create(RoleInfo, 13, OptionName.KnockouterCrewHp, new(10, 500, 10), 100, false);
        OptionOtherHp = IntegerOptionItem.Create(RoleInfo, 14, OptionName.KnockouterOtherHp, new(10, 500, 10), 150, false);
        // 体力 (最大 100)
        OptionPunchCost = FloatOptionItem.Create(RoleInfo, 15, OptionName.KnockouterPunchCost, new(0f, 50f, 1f), 5f, false);
        OptionStrongCost = FloatOptionItem.Create(RoleInfo, 16, OptionName.KnockouterStrongCost, new(0f, 100f, 5f), 25f, false);
        OptionRushMinStamina = FloatOptionItem.Create(RoleInfo, 17, OptionName.KnockouterRushMinStamina, new(0f, 100f, 5f), 50f, false);
        OptionRegenStowed = FloatOptionItem.Create(RoleInfo, 18, OptionName.KnockouterRegenStowed, new(0f, 50f, 1f), 10f, false);
        OptionRegenGloved = FloatOptionItem.Create(RoleInfo, 19, OptionName.KnockouterRegenGloved, new(0f, 20f, 0.5f), 3f, false);
        // 飛ばす距離・技の届く距離
        OptionPushStep = FloatOptionItem.Create(RoleInfo, 20, OptionName.KnockouterPushStep, new(0f, 2f, 0.1f), 0.3f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionStrongPush = FloatOptionItem.Create(RoleInfo, 21, OptionName.KnockouterStrongPush, new(0f, 4f, 0.25f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionRushRange = FloatOptionItem.Create(RoleInfo, 22, OptionName.KnockouterRushRange, new(0.5f, 4f, 0.1f), 1.8f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionWarpRange = FloatOptionItem.Create(RoleInfo, 23, OptionName.KnockouterWarpRange, new(1f, 10f, 0.5f), 4.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        // 使える技
        OptionCanRush = BooleanOptionItem.Create(RoleInfo, 24, OptionName.KnockouterCanRush, true, false);
        OptionCanWarp = BooleanOptionItem.Create(RoleInfo, 25, OptionName.KnockouterCanWarp, true, false);
        OptionCanThrow = BooleanOptionItem.Create(RoleInfo, 26, OptionName.KnockouterCanThrow, true, false);
        OptionCanUlt = BooleanOptionItem.Create(RoleInfo, 27, OptionName.KnockouterCanUlt, true, false);
        OptionCanSneak = BooleanOptionItem.Create(RoleInfo, 28, OptionName.KnockouterCanSneak, true, false);
        OptionSneakMissSuicide = BooleanOptionItem.Create(RoleInfo, 29, OptionName.KnockouterSneakMissSuicide, true, false)
            .SetParent(OptionCanSneak);
    }

    /******** 数字 (設定で変えられるもの) ********/
    private const float StaminaMax = 100f;
    private static float PunchCost => OptionPunchCost.GetFloat();
    private static float StrongCost => OptionStrongCost.GetFloat();
    private static float RushMinStamina => OptionRushMinStamina.GetFloat();
    /// <summary>体力の戻り (毎秒): グローブをしまっている時・グローブを出して殴っていない時・殴った直後</summary>
    private static float RegenStowed => OptionRegenStowed.GetFloat();
    private static float RegenGloved => OptionRegenGloved.GetFloat();
    private static float RegenAfterPunch => RegenGloved / 2f;
    private static int PunchDamage => OptionPunchDamage.GetInt();
    private static int StrongDamage => OptionStrongDamage.GetInt();
    private static int CrewHp => OptionCrewHp.GetInt();
    private static int OtherHp => OptionOtherHp.GetInt();
    private static float PushStep => OptionPushStep.GetFloat();
    private static float StrongPush => OptionStrongPush.GetFloat();
    private static float RushRange => OptionRushRange.GetFloat();
    private static float WarpRange => OptionWarpRange.GetFloat();
    /// <summary>連打できる間のキルクール (これより短いとボタンが乱れる)</summary>
    private const float PunchCooldown = 0.3f;
    private const float VisionRange = 6f, VisionRangeDark = 2.5f;
    private const float RushGap = 0.1f, RushTime = 1.6f;
    private const float UltStart = 0.7f, UltGap = 0.45f;
    private const int UltMaxVictims = 10;
    private const float KoTime = 2.2f;
    /// <summary>グローブ (ダミー) の位置: 足元から体の真ん中までの高さ・体の横の距離・パンチで前に出る距離</summary>
    private const float GloveY = 0.36f, GloveSide = 0.45f, GloveReach = 0.75f, GloveMoveGap = 0.1f;
    private const string GloveSprite = "<size=500%><color=#e8202a>●</color></size>";
    private static readonly Vector2 Far = new(60f, 60f);
    private const byte ColorRed = 0;
    private const float BodyRadius = 0.3f, WallGap = 0.35f;

    private static readonly List<Knockouter> Instances = new();

    /******** この人の状態 ********/
    private bool gloves;
    private float stamina;
    /// <summary>この時刻からキルボタン・技が使える (0 = まだ決めていない)</summary>
    private float readyAt;
    private bool readySynced;
    private float lastPunchAt = -10f;
    private bool busy, rushing, ultUsed, ultRunning;
    private int hand;
    private Skill shownSkill;
    private float skillCheckAt;
    private int shownStep = -1;
    /// <summary>殴った人 → 残りの HP (このノックアウターの分。会議で戻る)</summary>
    private readonly Dictionary<byte, int> hp = new();
    private readonly CustomNetObject[] gloveObj = new CustomNetObject[2];
    private readonly Vector2[] gloveSent = new Vector2[2];
    private readonly Vector2[] gloveOverride = new Vector2[2];
    private readonly float[] overrideUntil = new float[2];
    private float gloveTickAt;
    /// <summary>名前の演出: K.O. の出る時刻まで・百烈の最後の一撃の相手</summary>
    private float koUntil;
    private byte bangTarget = byte.MaxValue;
    private float bangUntil;
    private enum UltStage { Stance, Hit, Flash, KO }
    private UltStage ultStage;
    private readonly List<byte> ultVictims = new();
    private byte ultHit = byte.MaxValue;
    private int ultCount;

    private enum Skill { None, Rush, Warp, Throw, Ult }
    private bool Ready => readyAt > 0f && Time.time >= readyAt;

    [GameModuleInitializer]
    public static void Init() { }

    /******** ボタン ********/
    public bool IsKiller => false;
    public bool CanUseKillButton() => Player.IsAlive();
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => readyAt <= 0f ? OptionFirstCooldown.GetFloat() : Mathf.Max(PunchCooldown, readyAt - Time.time);
    public bool OverrideKillButtonText(out string text)
    {
        text = gloves ? "パンチ" : "不意打ち";
        return true;
    }
    public override string GetAbilityButtonText() => SkillLabel(shownSkill) ?? "技";

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = 1f;
        opt.SetVision(false);
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        info.DoKill = false;
        if (info.IsSuicide) return;
        var target = info.AttemptTarget;
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive() || !Ready || busy) return;
        if (target == null || !target.IsAlive() || CustomNetObject.Is(target)) return;
        if (gloves) Punch(target);
        else if (OptionCanSneak.GetBool()) SneakAttack(target);
    }

    // ペット: グローブを出す・しまう
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => 0.5f;
    public override void OnPet()
    {
        if (busy || !GameStates.IsInTask) return;
        SetGloves(!gloves);
    }

    // ファントム (透明にはならない): 今出せる技
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = CalculateKillCooldown();
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return false;
        var skill = CurrentSkill(out var target);
        switch (skill)
        {
            case Skill.Rush: Rush(target); break;
            case Skill.Warp: WarpPunch(target); break;
            case Skill.Throw: ThrowGlove(target); break;
            case Skill.Ult: Ult(); break;
        }
        return false;
    }

    /******** パンチ ********/
    private void Punch(PlayerControl target)
    {
        if (stamina < PunchCost) return;
        stamina -= PunchCost;
        lastPunchAt = Time.time;
        var dir = DirTo(target);
        SwingGlove(dir);
        Clang(target);
        if (Damage(target, PunchDamage)) return;
        PushBack(target, dir, PushStep, true);
    }

    /// <summary>不意打ち: クルーは一撃、人外は失敗して自滅。どちらでもキルクールは最初から</summary>
    private void SneakAttack(PlayerControl target)
    {
        var cd = OptionFirstCooldown.GetFloat();
        readyAt = Time.time + cd;
        readySynced = false;
        Player.SetKillCooldown(cd);
        if (Modules.BrawlMode.InGame || target.GetCustomRole().IsCrewmate()) // 大乱闘では誰にでも決まる
        {
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} に不意打ち (成功)", nameof(Knockouter));
            KnockOut(target);
            return;
        }
        if (!OptionSneakMissSuicide.GetBool())
        {
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} に不意打ち (失敗)", nameof(Knockouter));
            return;
        }
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} に不意打ち (失敗・自滅)", nameof(Knockouter));
        PlayerState.GetByPlayerId(Player.PlayerId).DeathReason = CustomDeathReason.Misfire;
        Player.RpcMurderPlayer(Player);
    }

    private static int MaxHpOf(PlayerControl pc) => pc.GetCustomRole().IsCrewmate() ? CrewHp : OtherHp;
    private int HpOf(PlayerControl pc) => hp.TryGetValue(pc.PlayerId, out var v) ? v : MaxHpOf(pc);

    /// <summary>HP を減らす。K.O. したら true</summary>
    private bool Damage(PlayerControl target, int damage)
    {
        var left = HpOf(target) - damage;
        if (left > 0)
        {
            hp[target.PlayerId] = left;
            Utils.NotifyRoles(SpecifySeer: target);
            Utils.NotifyRoles(SpecifySeer: Player);
            return false;
        }
        return KnockOut(target);
    }

    /// <summary>倒す。ガード (ガーディング・メディックなど) に止められたら HP 1 で残す</summary>
    private bool KnockOut(PlayerControl target, bool showKo = true)
    {
        if (target == null || !target.IsAlive()) return false;
        var info = new MurderInfo(Player, target, Player, target);
        if (!CustomRoleManager.RunGuards(info, target.GetRoleClass()) || !info.CanKill || !info.DoKill)
        {
            // 殴って削っていた時だけ 1 で残す (不意打ち・百烈・必殺を満タンから止められた時は減らさない)
            if (hp.ContainsKey(target.PlayerId)) hp[target.PlayerId] = 1;
            Logger.Info($"{Player.GetNameWithRole()} のパンチが {target.GetNameWithRole()} のガードに止められた", nameof(Knockouter));
            Utils.NotifyRoles(SpecifySeer: target);
            Utils.NotifyRoles(SpecifySeer: Player);
            return false;
        }
        hp.Remove(target.PlayerId);
        PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Kill;
        // 倒した人が相手の所へ移らないように、相手が自分で倒れる形にする (キルされた時の能力にはノックアウターが倒したと伝える)
        target.SetRealKiller(Player);
        CustomRoleManager.CheckMurderInfos[target.PlayerId] = new MurderInfo(Player, target, target, target);
        target.RpcMurderPlayer(target);
        Logger.Info($"{Player.GetNameWithRole()} が {target.GetNameWithRole()} を K.O.", nameof(Knockouter));
        if (showKo) ShowKo();
        return true;
    }

    private void ShowKo()
    {
        koUntil = Time.time + KoTime;
        Player.KillFlash();
        Utils.NotifyRoles(ForceLoop: true);
        _ = new LateTask(() => { if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true); }, KoTime + 0.05f, "Knockouter.KoEnd");
    }

    /// <summary>殴った音と光 (盾の演出)。キルボタンを持つ人に出すとその人のキルクールが最初からになるので、その人には出さない</summary>
    private void Clang(PlayerControl target)
    {
        Player.RpcProtectedMurderPlayer(target);
        if (!HasKillTimer(target)) target.RpcProtectedMurderPlayer(target);
    }
    private static bool HasKillTimer(PlayerControl pc)
        => pc.GetCustomRole().IsImpostor() || (pc.GetRoleClass() is IKiller k && k.CanUseKillButton());

    /// <summary>相手を dir へ下げ、下がった分だけ自分も前へ出る (壁があれば下がらない)</summary>
    private void PushBack(PlayerControl target, Vector2 dir, float dist, bool follow)
    {
        if (target == null || !target.IsAlive() || target.inVent || target.inMovingPlat || target.onLadder) return;
        var go = Reach(target.GetTruePosition(), dir, dist);
        if (go <= 0f) return;
        Warp(target, (Vector2)target.transform.position + dir * go);
        if (!follow || Player.inVent || Player.inMovingPlat || Player.onLadder) return;
        var mine = Reach(Player.GetTruePosition(), dir, go);
        if (mine > 0f) Warp(Player, (Vector2)Player.transform.position + dir * mine);
    }

    /******** 技 ********/
    private Skill CurrentSkill(out PlayerControl target)
    {
        target = null;
        if (!Player.IsAlive() || ultUsed || busy || !Ready) return Skill.None;
        var visible = VisibleTargets();
        if (visible.Count == 0) return Skill.None;
        if (!gloves) return OptionCanUlt.GetBool() ? Skill.Ult : Skill.None;
        target = visible[0];
        var d = Vector2.Distance(Player.GetTruePosition(), target.GetTruePosition());
        // 使えない技は飛ばして、次に遠くまで届く技にする
        if (d <= RushRange && OptionCanRush.GetBool()) return stamina >= RushMinStamina ? Skill.Rush : Skill.None;
        if (stamina < StrongCost) return Skill.None;
        if (d <= WarpRange && OptionCanWarp.GetBool()) return Skill.Warp;
        return OptionCanThrow.GetBool() ? Skill.Throw : Skill.None;
    }

    private static string SkillLabel(Skill s) => s switch
    {
        Skill.Rush => "百烈パンチ",
        Skill.Warp => "ワープパンチ",
        Skill.Throw => "グローブ投げ",
        Skill.Ult => "必殺",
        _ => null,
    };

    /// <summary>見えている人 (壁越しでない・視界の中)。近い順</summary>
    private List<PlayerControl> VisibleTargets()
    {
        var me = Player.GetTruePosition();
        var range = Utils.IsActive(SystemTypes.Electrical) ? VisionRangeDark : VisionRange;
        return Main.AllAlivePlayerControls.Where(t =>
                t != null && t.PlayerId != Player.PlayerId && !CustomNetObject.Is(t) && !t.inVent && !t.inMovingPlat && !t.onLadder
                && Vector2.Distance(me, t.GetTruePosition()) <= range
                && !PhysicsHelpers.AnythingBetween(me, t.GetTruePosition(), Constants.ShipAndObjectsMask, false))
            .OrderBy(t => Vector2.Distance(me, t.GetTruePosition())).ToList();
    }

    /// <summary>百烈パンチ: 二人とも止まり、グローブが交互に出続けて、最後の一撃で確定 K.O. (体力を全部使う)</summary>
    private void Rush(PlayerControl target)
    {
        busy = rushing = true;
        stamina = 0f;
        lastPunchAt = Time.time;
        var id = target.PlayerId;
        var speeds = Freeze(new[] { Player, target });
        Logger.Info($"{Player.GetNameWithRole()} : 百烈パンチ → {target.GetNameWithRole()}", nameof(Knockouter));
        Utils.NotifyRoles(ForceLoop: true);
        bool Valid() => GameStates.IsInTask && rushing && Player.IsAlive() && target != null && target.IsAlive();
        var hits = Mathf.RoundToInt(RushTime / RushGap);
        for (var i = 0; i < hits; i++)
        {
            var n = i;
            _ = new LateTask(() =>
            {
                if (!Valid()) return;
                SwingGlove(DirTo(target));
                if (n % 2 == 0) Clang(target);
            }, RushGap * i, "Knockouter.Rush");
        }
        // 最後の一撃 (バーン)
        _ = new LateTask(() =>
        {
            if (!Valid()) return;
            bangTarget = id;
            bangUntil = Time.time + 0.4f;
            SwingGlove(DirTo(target));
            Clang(target);
            Utils.NotifyRoles(ForceLoop: true);
        }, RushTime, "Knockouter.RushBang");
        _ = new LateTask(() =>
        {
            Unfreeze(speeds);
            if (Valid())
            {
                var dir = DirTo(target);
                if (!KnockOut(target)) PushBack(target, dir, StrongPush, false);
            }
            busy = rushing = false;
            if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true);
        }, RushTime + 0.3f, "Knockouter.RushEnd");
    }

    /// <summary>ワープパンチ: 相手の目の前 (自分の側) へ飛んで強いパンチ</summary>
    private void WarpPunch(PlayerControl target)
    {
        var me = Player.GetTruePosition();
        var t = target.GetTruePosition();
        var dir = (t - me).normalized;
        if (!TryLandNear(t, -dir, out var land)) return;
        stamina -= StrongCost;
        lastPunchAt = Time.time;
        MoveSelf(land);
        Logger.Info($"{Player.GetNameWithRole()} : ワープパンチ → {target.GetNameWithRole()}", nameof(Knockouter));
        _ = new LateTask(() =>
        {
            if (!GameStates.IsInTask || !Player.IsAlive() || target == null || !target.IsAlive()) return;
            var d = DirTo(target);
            SwingGlove(d);
            Clang(target);
            if (!Damage(target, StrongDamage)) PushBack(target, d, StrongPush, false);
        }, 0.12f, "Knockouter.WarpPunch");
    }

    /// <summary>グローブ投げ: 片方のグローブが相手へ飛んでいき、当たると強いパンチ</summary>
    private void ThrowGlove(PlayerControl target)
    {
        busy = true;
        stamina -= StrongCost;
        lastPunchAt = Time.time;
        hand ^= 1;
        var i = hand;
        var from = HandPos(i);
        const int steps = 6;
        const float gap = 0.06f;
        Logger.Info($"{Player.GetNameWithRole()} : グローブ投げ → {target.GetNameWithRole()}", nameof(Knockouter));
        for (var k = 1; k <= steps; k++)
        {
            var s = k;
            _ = new LateTask(() =>
            {
                if (!GameStates.IsInTask || target == null) return;
                var to = target.GetTruePosition() + new Vector2(0f, GloveY);
                SetGlove(i, Vector2.Lerp(from, to, (float)s / steps), 0.3f);
            }, gap * k, "Knockouter.Throw");
        }
        _ = new LateTask(() =>
        {
            busy = false;
            if (!GameStates.IsInTask || !Player.IsAlive() || target == null || !target.IsAlive()) return;
            var d = DirTo(target);
            Clang(target);
            if (!Damage(target, StrongDamage)) PushBack(target, d, StrongPush, false);
        }, gap * steps + 0.02f, "Knockouter.ThrowHit");
    }

    /// <summary>
    /// 必殺: 見えている人を全員止め、ワープしながら順に殴り、最後に全員まとめて K.O.
    /// 演出 (名前を巨大な文字に置き換える):
    ///   構え: 頭の上に金の「必殺」・相手に赤い「!!」・相手の画面が赤く光る
    ///   連撃: 相手の横へ飛ぶたびに、殴られた人に「ドンッ」・自分に「連撃 n」
    ///   白い閃光 → 全員倒れて、ノックアウターの体に巨大な赤い「K.O.」
    /// </summary>
    private void Ult()
    {
        var victims = VisibleTargets().Take(UltMaxVictims).ToList();
        if (victims.Count == 0) return;
        ultUsed = true;
        busy = ultRunning = true;
        ultStage = UltStage.Stance;
        ultHit = byte.MaxValue;
        ultCount = 0;
        ultVictims.Clear();
        ultVictims.AddRange(victims.Select(v => v.PlayerId));
        Logger.Info($"{Player.GetNameWithRole()} : 必殺 (当たり {victims.Count}人: {string.Join(", ", victims.Select(v => v.GetNameWithRole()))})", nameof(Knockouter));
        var speeds = Freeze(new List<PlayerControl>(victims) { Player });
        foreach (var v in victims) v.KillFlash();
        Utils.NotifyRoles(ForceLoop: true);

        var center = victims.Aggregate(Vector2.zero, (acc, v) => acc + v.GetTruePosition()) / victims.Count;
        for (var i = 0; i < victims.Count; i++)
        {
            var v = victims[i];
            var n = i;
            _ = new LateTask(() =>
            {
                if (!ultRunning || !GameStates.IsInTask || !Player.IsAlive() || v == null || !v.IsAlive()) return;
                var vp = v.GetTruePosition();
                // 相手の横へ (左右を入れ替えながら)。壁の中には行かない
                var away = vp - center;
                var side = away.sqrMagnitude > 0.01f ? away.normalized : (n % 2 == 0 ? Vector2.left : Vector2.right);
                if (n % 2 == 1) side = new Vector2(-side.y, side.x);
                if (TryLandNear(vp, side, out var land)) MoveSelf(land);
                ultStage = UltStage.Hit;
                ultHit = v.PlayerId;
                ultCount = n + 1;
                SwingGlove(DirTo(v));
                Clang(v);
                Utils.NotifyRoles(ForceLoop: true);
            }, UltStart + UltGap * i, "Knockouter.UltHit");
        }
        var finish = UltStart + UltGap * victims.Count + 0.2f;
        _ = new LateTask(() =>
        {
            if (!ultRunning || !GameStates.IsInTask) return;
            ultStage = UltStage.Flash;
            ultHit = byte.MaxValue;
            Utils.NotifyRoles(ForceLoop: true);
        }, finish, "Knockouter.UltFlash");
        _ = new LateTask(() =>
        {
            Unfreeze(speeds);
            if (!ultRunning || !GameStates.IsInTask || !Player.IsAlive()) { EndUlt(); return; }
            ultStage = UltStage.KO;
            foreach (var v in victims) KnockOut(v, false);
            koUntil = Time.time + KoTime;
            Player.KillFlash();
            Utils.NotifyRoles(ForceLoop: true);
        }, finish + 0.35f, "Knockouter.UltKo");
        _ = new LateTask(() => { Unfreeze(speeds); EndUlt(); }, finish + 0.35f + KoTime, "Knockouter.UltEnd");
    }
    private void EndUlt()
    {
        if (!ultRunning) return;
        ultRunning = busy = false;
        ultVictims.Clear();
        if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true);
    }

    /******** 動き ********/
    private Vector2 DirTo(PlayerControl target)
    {
        var d = target.GetTruePosition() - Player.GetTruePosition();
        return d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.right;
    }

    /// <summary>at から dir の側の、壁に重ならない所 (0.7 まで)。だめなら横も試す</summary>
    private static bool TryLandNear(Vector2 at, Vector2 dir, out Vector2 land)
    {
        foreach (var d in new[] { dir, new Vector2(-dir.y, dir.x), new Vector2(dir.y, -dir.x), -dir })
        {
            var go = Reach(at, d, 0.7f);
            if (go < 0.3f) continue;
            land = at + d * go;
            return true;
        }
        land = at;
        return false;
    }

    /// <summary>from から dir へ、壁に当たらずに行ける距離 (max まで・0.1 刻み)</summary>
    private static float Reach(Vector2 from, Vector2 dir, float max)
    {
        var go = 0f;
        for (var d = 0.1f; d <= max + 0.001f; d += 0.1f)
        {
            if (PhysicsHelpers.AnyNonTriggersBetween(from, dir, d + WallGap, Constants.ShipAndObjectsMask)) break;
            if (OverlapsWall(from + dir * d)) continue;
            go = d;
        }
        return go;
    }
    private static bool OverlapsWall(Vector2 pos)
    {
        foreach (var col in Physics2D.OverlapCircleAll(pos, BodyRadius, Constants.ShipAndObjectsMask))
            if (col != null && !col.isTrigger) return true;
        return false;
    }
    private static void Warp(PlayerControl pc, Vector2 position) => RandomSpawn.TP(pc.NetTransform, position);
    /// <summary>足元 (GetTruePosition) を truePos に合わせて瞬間移動する</summary>
    private void MoveSelf(Vector2 truePos)
    {
        if (!Player.IsAlive() || Player.inVent) return;
        Warp(Player, truePos + ((Vector2)Player.transform.position - Player.GetTruePosition()));
    }

    private static Dictionary<byte, float> Freeze(IEnumerable<PlayerControl> players)
    {
        var speeds = new Dictionary<byte, float>();
        foreach (var p in players)
        {
            if (p == null) continue;
            speeds[p.PlayerId] = Main.AllPlayerSpeed.TryGetValue(p.PlayerId, out var v) ? v : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);
            Main.AllPlayerSpeed[p.PlayerId] = Main.MinSpeed;
            p.MarkDirtySettings();
        }
        return speeds;
    }
    /// <summary>止めた足を戻す (2 回呼ばれても 1 回だけ戻す)</summary>
    private static void Unfreeze(Dictionary<byte, float> speeds)
    {
        foreach (var (id, speed) in speeds)
        {
            var p = Utils.GetPlayerById(id);
            if (p == null) continue;
            Main.AllPlayerSpeed[id] = speed;
            p.MarkDirtySettings();
        }
        speeds.Clear();
    }

    /******** グローブ (ダミー) ********/
    private void SetGloves(bool on)
    {
        if (gloves == on) return;
        gloves = on;
        if (on)
        {
            for (var i = 0; i < 2; i++)
            {
                if (gloveObj[i] == null || gloveObj[i].IsGone) gloveObj[i] = CustomNetObject.Create(GloveSprite, HandPos(i), ColorRed);
                else SetGlove(i, HandPos(i), 0f);
            }
        }
        else HideGloves();
        Logger.Info($"{Player.GetNameWithRole()} : グローブを{(on ? "出した" : "しまった")}", nameof(Knockouter));
        skillCheckAt = 0f;
        Utils.NotifyRoles(SpecifySeer: Player);
    }
    private void HideGloves()
    {
        for (var i = 0; i < 2; i++)
        {
            overrideUntil[i] = 0f;
            gloveObj[i]?.MoveTo(Far);
            gloveSent[i] = Far;
        }
    }
    /// <summary>グローブ i の今の位置 (パンチ・投げの最中はその位置)</summary>
    private Vector2 HandPos(int i)
    {
        if (Time.time < overrideUntil[i]) return gloveOverride[i];
        return Player.GetTruePosition() + new Vector2(i == 0 ? -GloveSide : GloveSide, GloveY);
    }
    /// <summary>グローブ i を pos に置く (hold 秒の間は手に戻さない)</summary>
    private void SetGlove(int i, Vector2 pos, float hold)
    {
        gloveOverride[i] = pos;
        overrideUntil[i] = hold > 0f ? Time.time + hold : 0f;
        if (gloveObj[i] == null || gloveObj[i].IsGone) return;
        gloveObj[i].MoveTo(pos);
        gloveSent[i] = pos;
    }
    /// <summary>パンチ: グローブを交互に前へ出す</summary>
    private void SwingGlove(Vector2 dir)
    {
        hand ^= 1;
        overrideUntil[hand ^ 1] = 0f;
        var center = Player.GetTruePosition() + new Vector2(0f, GloveY);
        SetGlove(hand, center + dir * GloveReach, 0.15f);
    }
    private void TickGloves()
    {
        if (!gloves) return;
        for (var i = 0; i < 2; i++)
        {
            var g = gloveObj[i];
            if (g == null || g.IsGone) continue;
            var pos = HandPos(i);
            if ((pos - gloveSent[i]).sqrMagnitude < 0.0016f) continue;
            g.MoveTo(pos);
            gloveSent[i] = pos;
        }
    }

    /******** 毎フレーム ********/
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        if (!Player.IsAlive())
        {
            if (gloves) { gloves = false; HideGloves(); }
            return;
        }
        var now = Time.time;
        if (readyAt <= 0f)
        {
            readyAt = now + OptionFirstCooldown.GetFloat();
            Player.SetKillCooldown(OptionFirstCooldown.GetFloat());
        }
        // 最初のキルクールが明けたら、キルクールを連打できる長さにする。
        // 本編の設定のキルクール (Main.AllPlayerKillCooldown) は ResetKillCooldown でしか変わらず、
        // パンチの盾の演出 (RpcProtectedMurderPlayer) でキルクールがその半分に戻るので、ここで短くしておく
        if (!readySynced && now >= readyAt)
        {
            readySynced = true;
            Player.ResetKillCooldown();
            Player.SyncSettings();
        }
        if (!busy)
        {
            var regen = !gloves ? RegenStowed : now - lastPunchAt < 1.5f ? RegenAfterPunch : RegenGloved;
            stamina = Mathf.Min(StaminaMax, stamina + Time.fixedDeltaTime * regen);
        }
        if (now >= gloveTickAt)
        {
            gloveTickAt = now + GloveMoveGap;
            TickGloves();
        }
        if (now >= skillCheckAt)
        {
            skillCheckAt = now + 0.2f;
            var skill = CurrentSkill(out _);
            if (skill != shownSkill)
            {
                shownSkill = skill;
                Utils.NotifyRoles(SpecifySeer: Player);
            }
        }
        var step = Mathf.FloorToInt(stamina / 10f) + (gloves ? 100 : 0) + (Ready ? 1000 : 0);
        if (step != shownStep)
        {
            shownStep = step;
            Utils.NotifyRoles(SpecifySeer: Player);
        }
    }

    /******** 会議 ********/
    public override void OnStartMeeting()
    {
        // ダミーは会議の前に全部消える (CustomNetObject.HideForMeeting)。会議の後に出し直す
        gloves = false;
        for (var i = 0; i < 2; i++) { gloveObj[i] = null; overrideUntil[i] = 0f; }
        stamina = StaminaMax;
        hp.Clear();
        busy = rushing = ultRunning = false;
        ultVictims.Clear();
        koUntil = bangUntil = 0f;
        shownSkill = Skill.None;
    }
    public override void AfterMeetingTasks()
    {
        var cd = OptionFirstCooldown.GetFloat();
        readyAt = Time.time + cd;
        readySynced = false;
        Player.SetKillCooldown(cd);
    }

    /******** 勝ち ********/
    /// <summary>人数の判定 (CheckGameEndPatch) で呼ぶ。自分以外が全員死んだノックアウターがいれば単独勝利</summary>
    public static bool CheckWinByLivingPlayers()
    {
        foreach (var k in Instances)
        {
            if (k.Player == null || !k.Player.IsAlive()) continue;
            if (Main.AllAlivePlayerControls.Any(p => p.PlayerId != k.Player.PlayerId && !CustomNetObject.Is(p) && !p.Is(CountTypes.OutOfGame))) continue;
            CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Knockouter);
            CustomWinnerHolder.WinnerIds.Add(k.Player.PlayerId);
            Logger.Info($"ノックアウターの単独勝利: {k.Player.GetNameWithRole()}", nameof(Knockouter));
            return true;
        }
        return false;
    }
    /// <summary>ノックアウターが生きている間は、ほかの陣営は人数では勝てない</summary>
    public static bool AnyAlive => Instances.Any(k => k.Player != null && k.Player.IsAlive());

    /// <summary>連打のパンチを、連打キルのガードで止めない</summary>
    public static bool IgnoreRapidKillGuard(PlayerControl killer)
        => killer != null && Instances.Any(k => k.Player != null && k.Player.PlayerId == killer.PlayerId);

    /******** 表示 ********/
    // 名前の横: 百烈パンチの最中は全員に。今出せる技は本人だけに
    private static string GetMarkOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        if (isForMeeting || seen.GetRoleClass() is not Knockouter k || !seen.IsAlive()) return "";
        if (k.rushing) return "<size=130%><color=#ffd84d>百烈パンチ!!</color></size>";
        if (seer.PlayerId != seen.PlayerId) return "";
        var label = SkillLabel(k.shownSkill);
        if (label == null) return "";
        var color = k.shownSkill == Skill.Ult ? "#ff3b3b" : "#ffd84d";
        return $"<color={color}>[{label}]</color>";
    }

    // 殴られた人の HP: 本人と、殴ったノックアウターにだけ (数字で)
    private static string GetSuffixOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        if (isForMeeting || !seen.IsAlive()) return "";
        foreach (var k in Instances)
        {
            if (!k.hp.TryGetValue(seen.PlayerId, out var v)) continue;
            if (seer.PlayerId != seen.PlayerId && (k.Player == null || seer.PlayerId != k.Player.PlayerId)) continue;
            var max = MaxHpOf(seen);
            var color = v * 2 > max ? "#7fff7f" : v * 4 > max ? "#ffd84d" : "#ff4d4d";
            return $"<size=80%><color={color}>HP {v}/{max}</color></size>";
        }
        return "";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || isForMeeting || !Player.IsAlive()) return "";
        var bars = Mathf.Clamp(Mathf.FloorToInt(stamina / 10f), 0, 10);
        var color = stamina >= 50f ? "#7fff7f" : stamina >= 25f ? "#ffd84d" : "#ff6666";
        var gauge = $"体力 <color={color}>{new string('■', bars)}{new string('□', 10 - bars)}</color>";
        var state = !Ready ? "構え中…" : gloves ? "グローブ" : "素手";
        return Utils.ColorString(RoleInfo.RoleColor, $"{gauge}　{state}") + (ultUsed || !OptionCanUlt.GetBool() ? "" : "　<color=#ff3b3b>必殺 残り1</color>");
    }

    /******** 名前の演出 (WaveCannonBeam.TryGetName から) ********/
    public static bool NamesActive => Instances.Any(k => k.ultRunning || Time.time < k.koUntil || Time.time < k.bangUntil);

    public static bool TryGetName(PlayerControl seer, PlayerControl target, out string name)
    {
        name = null;
        var now = Time.time;
        foreach (var k in Instances)
        {
            if (k.Player == null) continue;
            if (target.PlayerId == k.Player.PlayerId)
            {
                if (k.ultRunning) { name = k.UltName(); return true; }
                if (now < k.koUntil) { name = "<line-height=900%>\n<size=700%><color=#ff2020>K.O.</color></size></line-height>"; return true; }
                continue;
            }
            if (!target.IsAlive()) continue;
            if (now < k.bangUntil && target.PlayerId == k.bangTarget)
            {
                name = "<size=400%><color=#ffd84d>バーンッ</color></size>";
                return true;
            }
            if (k.ultRunning && k.ultVictims.Contains(target.PlayerId))
            {
                name = target.PlayerId == k.ultHit ? "<size=350%><color=#ffd84d>ドンッ</color></size>" : "<size=300%><color=#ff3b3b>!!</color></size>";
                return true;
            }
        }
        return false;
    }

    private string UltName() => ultStage switch
    {
        UltStage.Stance => "<line-height=900%>\n<size=700%><color=#ffd84d>必殺</color></size></line-height>",
        UltStage.Hit => $"<size=250%><color=#ffd84d>連撃 {ultCount}</color></size>",
        // 白い閃光 (体に重ねる)
        UltStage.Flash => "<line-height=5160%>\n<size=6000%><color=#ffffff>███</color></size></line-height>",
        // 体に重なる巨大な K.O.
        _ => "<line-height=1290%>\n<size=1500%><color=#ff1f1f>K.O.</color></size></line-height>",
    };
}
