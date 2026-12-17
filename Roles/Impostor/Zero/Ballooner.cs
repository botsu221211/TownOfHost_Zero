using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// バルーナー / Ballooner (TownOfHost-K から移植・ファントム置き換えのインポスター)
///   タスクの間に歩くと風船がふくらみ、爆破範囲が広がる (最大まで)。会議の後は空気が抜けて少し狭まる
///   ファントムボタン = 破裂: 爆破範囲が 0 より大きい時に、範囲の中の人を爆破する (透明にはならない)。使うと風船は最小に戻る
///   設定で: 使った後に自分も巻き込まれる・インポスターを巻き込む
/// </summary>
public sealed class Ballooner : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Ballooner),
            player => new Ballooner(player),
            CustomRoles.Ballooner,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3700,
            SetupOptionItem,
            "バルーナー"
        );
    public Ballooner(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        ResetBalloon();
    }

    private static OptionItem OptionKillCooldown, OptionAbilityCooldown, OptionMinBoomDis, OptionMaxBoomDis,
        OptionChargeWalk, OptionChargeStep, OptionAfterMeetingRemoveCharge, OptionSuicide, OptionTargetImpostor, OptionSyncCooldown;
    enum OptionName
    {
        BalloonerMinBoomDis, BalloonerMaxBoomDis,
        BalloonerChargeWalk, BalloonerChargeStep,
        BalloonerSuicide, BalloonerAfterMeetingRemoveCharge,
        BalloonerTargetImpostor,
        BalloonerSyncCooldown,
    }
    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false).SetValueFormat(OptionFormat.Seconds);
        OptionAbilityCooldown = FloatOptionItem.Create(RoleInfo, 11, GeneralOption.Cooldown, new(2.5f, 180f, 2.5f), 30f, false).SetValueFormat(OptionFormat.Seconds);
        OptionMinBoomDis = FloatOptionItem.Create(RoleInfo, 12, OptionName.BalloonerMinBoomDis, new(-5f, 10f, 0.25f), 0f, false).SetValueFormat(OptionFormat.Multiplier);
        OptionMaxBoomDis = FloatOptionItem.Create(RoleInfo, 13, OptionName.BalloonerMaxBoomDis, new(0.25f, 15f, 0.25f), 3f, false).SetValueFormat(OptionFormat.Multiplier);
        OptionChargeWalk = FloatOptionItem.Create(RoleInfo, 14, OptionName.BalloonerChargeWalk, new(1f, 300f, 1f), 60f, false);
        OptionChargeStep = FloatOptionItem.Create(RoleInfo, 15, OptionName.BalloonerChargeStep, new(0.1f, 5f, 0.05f), 0.5f, false).SetValueFormat(OptionFormat.Multiplier);
        OptionAfterMeetingRemoveCharge = FloatOptionItem.Create(RoleInfo, 16, OptionName.BalloonerAfterMeetingRemoveCharge, new(0f, 30f, 0.5f), 0.5f, false).SetValueFormat(OptionFormat.Multiplier);
        OptionSuicide = BooleanOptionItem.Create(RoleInfo, 17, OptionName.BalloonerSuicide, false, false);
        OptionTargetImpostor = BooleanOptionItem.Create(RoleInfo, 18, OptionName.BalloonerTargetImpostor, true, false);
        OptionSyncCooldown = BooleanOptionItem.Create(RoleInfo, 19, OptionName.BalloonerSyncCooldown, false, false);
    }

    private static float MinBoomDis => OptionMinBoomDis.GetFloat();
    private static float MaxBoomDis => OptionMaxBoomDis.GetFloat();
    /// <summary>今の爆破範囲 (0 以下なら使えない)</summary>
    private float nowBoomDis;
    /// <summary>次にふくらむまでに歩いた距離</summary>
    private float walked;
    private Vector2 oldPosition = new(50f, 50f);
    /// <summary>キルボタンが使えるようになる時刻 (ホストで数える。ボタンを押した後にキルボタンの待ちを戻すのに使う。負 = まだ分からない)</summary>
    private float killReadyAt = -1f;

    private void ResetBalloon()
    {
        nowBoomDis = OptionMinBoomDis.GetFloat();
        walked = 0f;
    }

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = OptionAbilityCooldown.GetFloat();
        AURoleOptions.PhantomDuration = 1f;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !player.IsAlive()) return;
        if (killReadyAt < 0f && GameStates.IsInTask)
            killReadyAt = Time.time + (Options.FixFirstKillCooldown.GetBool() ? CalculateKillCooldown() : 10f);
        var pos = player.GetTruePosition();
        // 歩いた時だけ数える (ベント・はしご・昇降機・動けない時は数えない)
        if (oldPosition == new Vector2(50f, 50f) || MaxBoomDis <= nowBoomDis || !GameStates.IsInTask
            || player.inVent || player.inMovingPlat || player.onLadder || !player.CanMove
            || player.MyPhysics.Animations.IsPlayingEnterVentAnimation() || player.MyPhysics.Animations.IsPlayingAnyLadderAnimation())
        {
            oldPosition = pos;
            return;
        }
        var d = Vector2.Distance(oldPosition, pos);
        oldPosition = pos;
        if (d > 3f) return; // ワープ (テレポート) は歩いたことにしない
        walked += d;
        if (walked < OptionChargeWalk.GetFloat()) return;
        walked = 0f;
        nowBoomDis = Mathf.Round(Mathf.Clamp(nowBoomDis + OptionChargeStep.GetFloat(), MinBoomDis, MaxBoomDis) * 100f) / 100f;
        Utils.NotifyRoles(SpecifySeer: player);
    }

    public override void AfterMeetingTasks()
    {
        killReadyAt = Time.time + CalculateKillCooldown();
        oldPosition = new(50f, 50f);
        nowBoomDis = Mathf.Round(Mathf.Clamp(nowBoomDis - OptionAfterMeetingRemoveCharge.GetFloat(), MinBoomDis, MaxBoomDis) * 100f) / 100f;
        Utils.NotifyRoles(SpecifySeer: Player);
    }
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!info.CanKill || !info.DoKill) return;
        killReadyAt = Time.time + CalculateKillCooldown();
        // 同期: キルしたら破裂のクールも最初から
        if (OptionSyncCooldown.GetBool()) Player.RpcResetAbilityCooldown();
    }
    private float KillCooldownLeft()
        => Player.AmOwner ? Mathf.Max(0f, Player.killTimer)
            : killReadyAt < 0f ? CalculateKillCooldown() : Mathf.Max(0f, killReadyAt - Time.time);

    // ───── 破裂 (ファントムのボタン) ─────
    public override string GetAbilityButtonText() => Translator.GetString("BalloonerAbility");
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルボタンの待ちはさわらない
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        killReadyAt = Time.time + KillCooldownLeft();
        KeepKillCooldown();
        if (nowBoomDis <= 0f) return false;

        canResetAbilityCooldown = true;
        // 同期: 破裂したらキルクールも最初から
        if (OptionSyncCooldown.GetBool()) killReadyAt = Time.time + CalculateKillCooldown();
        var range = nowBoomDis;
        var me = Player.GetTruePosition();
        var suicide = OptionSuicide.GetBool();
        var victims = Main.AllAlivePlayerControls
            .Where(p => !CustomNetObject.Is(p)
                && (p.PlayerId != Player.PlayerId || suicide)
                && (p.PlayerId == Player.PlayerId || OptionTargetImpostor.GetBool() || p.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor)
                && Vector2.Distance(me, p.GetTruePosition()) <= range)
            .ToArray();
        Logger.Info($"{Player.GetNameWithRole()} : 風船が破裂 (範囲 {range}・{victims.Length} 人)", nameof(Ballooner));
        foreach (var pc in Main.AllAlivePlayerControls)
            if (!CustomNetObject.Is(pc) && Vector2.Distance(me, pc.GetTruePosition()) <= range + 1f) pc.KillFlash();
        // 自分は最後に (先に死ぬと、ほかの人のキルした人が付かないことがある)
        foreach (var pc in victims.OrderBy(p => p.PlayerId == Player.PlayerId))
        {
            if (!pc.IsAlive()) continue;
            PlayerState.GetByPlayerId(pc.PlayerId).DeathReason = CustomDeathReason.Bombed;
            pc.SetRealKiller(Player);
            pc.RpcMurderPlayer(pc);
        }
        ResetBalloon();
        if (OptionSyncCooldown.GetBool() && Player.IsAlive()) killCooldown = CalculateKillCooldown();
        Utils.NotifyRoles();
        return false;
    }

    /// <summary>ファントムのボタンの後、本人の画面でキルクールが 0 になるので、押す前の残りを入れ直す (スマッシャーと同じ)</summary>
    private void KeepKillCooldown()
    {
        _ = new LateTask(() =>
        {
            if (Player == null || !Player.IsAlive() || !GameStates.IsInTask) return;
            var left = killReadyAt - Time.time;
            if (left <= 0.3f) return;
            Player.SetKillCooldown(left);
        }, VanishCancelAppearDelay + 0.3f, "Ballooner.KeepKillCooldown");
    }

    // ───── 表示 ─────
    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(nowBoomDis <= 0f ? Color.gray : MaxBoomDis <= nowBoomDis ? Palette.ImpostorRed : new Color32(255, 140, 0, 255), $"({nowBoomDis})");
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || seer != Player || seen != Player || !Player.IsAlive()) return "";
        var text = "";
        if (MaxBoomDis > nowBoomDis) text = Translator.GetString("BalloonerLowerText1");
        if (nowBoomDis > 0f) text += (text != "" ? "\n" : "") + Translator.GetString("BalloonerLowerText2");
        if (!isForHud) text = $"<size=60%>{text}</size>";
        return Utils.ColorString(new Color32(255, 140, 0, 255), text);
    }
}
