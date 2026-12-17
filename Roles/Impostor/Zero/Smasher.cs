using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// スマッシャー / Smasher (ExtremeRoles から移植・ファントム置き換えのインポスター)
///   ファントムボタン = スマッシュ: キル範囲の中で一番近い人を、普通のキルと同じ処理でキルする
///     キルボタンとは別のクールダウン (ファントムのクール) で、使える回数に限りがある
///     スマッシュでキルするとキルボタンの待ちは変わらず、次にキルボタンでキルした後のキルクールがペナルティの分だけ長くなる
///     ペナルティはキルの処理が通った時だけ (守護天使に守られた時は付く・ガード役職に止められた時は付かない)
///   設定: 自分だけの視界・キルクール・キル範囲
/// </summary>
public sealed class Smasher : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Smasher),
            player => new Smasher(player),
            CustomRoles.Smasher,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3300,
            SetupOptionItem,
            "スマッシャー"
        );
    public Smasher(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        smashLeft = OptionSmashCount.GetInt();
    }

    private static OptionItem OptionHasVision, OptionVision, OptionVisionAffected;
    private static OptionItem OptionHasKillCooldown, OptionKillCooldown;
    private static OptionItem OptionHasKillRange, OptionKillRange;
    private static OptionItem OptionSmashCooldown, OptionSmashCount, OptionSmashPenalty;
    private static readonly string[] KillRanges = { "SmasherKillRangeShort", "SmasherKillRangeNormal", "SmasherKillRangeLong" };
    enum OptionName
    {
        SmasherHasVision,
        SmasherVision,
        SmasherVisionAffected,
        SmasherHasKillCooldown,
        SmasherHasKillRange,
        SmasherKillRange,
        SmasherSmashCooldown,
        SmasherSmashCount,
        SmasherSmashPenalty,
    }
    private static void SetupOptionItem()
    {
        OptionHasVision = BooleanOptionItem.Create(RoleInfo, 10, OptionName.SmasherHasVision, false, false);
        OptionVision = FloatOptionItem.Create(RoleInfo, 11, OptionName.SmasherVision, new(0.25f, 5f, 0.25f), 1.5f, false, OptionHasVision)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionVisionAffected = BooleanOptionItem.Create(RoleInfo, 12, OptionName.SmasherVisionAffected, false, false, OptionHasVision);
        OptionHasKillCooldown = BooleanOptionItem.Create(RoleInfo, 13, OptionName.SmasherHasKillCooldown, false, false);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 14, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false, OptionHasKillCooldown)
            .SetValueFormat(OptionFormat.Seconds);
        OptionHasKillRange = BooleanOptionItem.Create(RoleInfo, 15, OptionName.SmasherHasKillRange, false, false);
        OptionKillRange = StringOptionItem.Create(RoleInfo, 16, OptionName.SmasherKillRange, KillRanges, 1, false, OptionHasKillRange);
        OptionSmashCooldown = FloatOptionItem.Create(RoleInfo, 17, OptionName.SmasherSmashCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSmashCount = IntegerOptionItem.Create(RoleInfo, 18, OptionName.SmasherSmashCount, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
        OptionSmashPenalty = FloatOptionItem.Create(RoleInfo, 19, OptionName.SmasherSmashPenalty, new(0f, 60f, 2.5f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    private int smashLeft;
    /// <summary>次にキルボタンでキルした時に足すキルクール (スマッシュが通るたびに増える)</summary>
    private float penalty;
    /// <summary>キルボタンが使えるようになる時刻 (ホストで数える。スマッシュの後にキルボタンの待ちを戻すのに使う。負 = まだ分からない)</summary>
    private float killReadyAt = -1f;
    private bool smashing;

    private static float BaseKillCooldown => OptionHasKillCooldown.GetBool() ? OptionKillCooldown.GetFloat() : Options.DefaultKillCooldown;
    public float CalculateKillCooldown() => BaseKillCooldown + penalty;

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = OptionSmashCooldown.GetFloat();
        // 透明の長さ: スマッシュでキルすると、本人の画面で透明から戻す知らせが効かないことがある。短くして自分で戻るようにする (チャージャーと同じ)
        AURoleOptions.PhantomDuration = 1f;
        if (OptionHasVision.GetBool())
        {
            // 視界効果 (停電など) を受ける = クルーと同じ視界の扱い
            bool affected = OptionVisionAffected.GetBool();
            opt.SetVision(!affected);
            opt.SetFloat(affected ? FloatOptionNames.CrewLightMod : FloatOptionNames.ImpostorLightMod, OptionVision.GetFloat());
        }
        if (OptionHasKillRange.GetBool())
            opt.SetInt(Int32OptionNames.KillDistance, OptionKillRange.GetValue());
    }

    private float KillRange => NormalGameOptionsV12.KillDistances[Mathf.Clamp(
        OptionHasKillRange.GetBool() ? OptionKillRange.GetValue() : Main.NormalOptions.KillDistance, 0, 2)];

    public override void OnFixedUpdate(PlayerControl player)
    {
        // 試合の最初のキルクール (本編は 10 秒。最初のキルクールを直す設定の時は、その秒数)
        if (killReadyAt < 0f && AmongUsClient.Instance.AmHost && GameStates.IsInTask)
            killReadyAt = Time.time + (Options.FixFirstKillCooldown.GetBool() ? CalculateKillCooldown() : 10f);
    }
    public override void AfterMeetingTasks() => killReadyAt = Time.time + CalculateKillCooldown();

    /// <summary>キルボタンを押した: ここからキルクールが最初から (キルが止められた時も、テストモードでも同じ)</summary>
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!smashing && info.CanKill && info.DoKill) killReadyAt = Time.time + CalculateKillCooldown();
    }

    /// <summary>今のキルボタンの残り秒数。ホストは本当の値、ゲストはホストで数えた目安</summary>
    private float KillCooldownLeft()
        => Player.AmOwner ? Mathf.Max(0f, Player.killTimer)
            : killReadyAt < 0f ? CalculateKillCooldown() : Mathf.Max(0f, killReadyAt - Time.time);

    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (smashing || info.IsSuicide) return;
        // キルボタンでキルした: ここで使ったキルクールにペナルティが入っている。次からは元のキルクールに戻す
        killReadyAt = Time.time + CalculateKillCooldown();
        if (penalty <= 0f) return;
        Logger.Info($"{Player.GetNameWithRole()} : キルクールのペナルティ {penalty} 秒を使った", nameof(Smasher));
        penalty = 0f;
        _ = new LateTask(() =>
        {
            if (Player == null) return;
            Player.ResetKillCooldown();
            Player.SyncSettings();
        }, 0.5f, "Smasher.PenaltyReset");
    }

    /// <summary>ファントムボタン = スマッシュ</summary>
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルボタンの待ちはさわらない
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        // スマッシュの前のキルボタンの残り (キルするとホストの手元の値が最初からになるので、先に取っておく)
        killReadyAt = Time.time + KillCooldownLeft();
        KeepKillCooldownAfterSmash();
        if (smashLeft <= 0) return false;
        var me = Player.GetTruePosition();
        var target = Main.AllAlivePlayerControls
            .Where(p => p != Player && !CustomNetObject.Is(p) && !p.inVent && !p.inMovingPlat && !p.onLadder
                && p.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor
                && Vector2.Distance(me, p.GetTruePosition()) <= KillRange
                && !PhysicsHelpers.AnythingBetween(me, p.GetTruePosition(), Constants.ShipAndObjectsMask, false))
            .OrderBy(p => Vector2.Distance(me, p.GetTruePosition()))
            .FirstOrDefault();
        if (target == null) return false;

        smashLeft--;
        canResetAbilityCooldown = true;
        smashing = true;
        bool success;
        try { success = CustomRoleManager.OnCheckMurder(Player, target, true); }
        finally { smashing = false; }
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} にスマッシュ ({(success ? "成功" : "止められた")}・残り {smashLeft} 回)", nameof(Smasher));
        if (success)
        {
            target.SetRealKiller(Player, true);
            penalty += OptionSmashPenalty.GetFloat();
            // キルした時に本人のキルクールが最初からになるので、スマッシュの前の残りに戻す
            killCooldown = Mathf.Max(0.1f, killReadyAt - Time.time);
        }
        Utils.NotifyRoles(SpecifySeer: Player);
        return false;
    }

    /// <summary>
    /// ファントムのボタンを押した後、本人の画面で透明から戻る時にキルクールが 0 になる (キルボタンがすぐ押せてしまう)。
    /// 戻った後に、スマッシュの前の残りをもう一度入れ直す
    /// </summary>
    private void KeepKillCooldownAfterSmash()
    {
        _ = new LateTask(() =>
        {
            if (Player == null || !Player.IsAlive() || !GameStates.IsInTask) return;
            var left = killReadyAt - Time.time;
            if (left <= 0.3f) return; // もう押せる時間なら、そのままでいい
            Logger.Info($"{Player.GetNameWithRole()} : スマッシュの後にキルクールを入れ直す (残り {left:0.0} 秒)", nameof(Smasher));
            Player.SetKillCooldown(left);
        }, VanishCancelAppearDelay + 0.3f, "Smasher.KeepKillCooldown");
    }

    public override string GetAbilityButtonText() => Translator.GetString("SmasherSmash");
    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(smashLeft > 0 ? RoleInfo.RoleColor : Color.gray, $"[{smashLeft}]");
}
