using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;
using TownOfHostZero.Roles.Crewmate;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// 赤鼻のトナカイさん / トナカイ (TOH_Zero)
/// ・サンタがいる時だけ出る第三陣営。サンタが誰か分かる。判定・カウントは最初クルー
/// ・サンタにプレゼントされると覚醒: カウントがトナカイになり、キルできるようになる(勝利条件はジャッカルと同じ)
///   プレゼントしたサンタもカウントがトナカイになり、トナカイが勝つと追加勝利(元の勝利条件は無くなる)。
///   設定で、トナカイが死ぬとそのサンタが後追いする
/// ・覚醒する前にサンタが全員死ぬと「後悔」: キルできるようになるが、設定秒数キルしないと自爆する(勝利条件はジャッカルと同じ)
/// ・覚醒前の勝利条件: クルーの勝利に追加勝利
/// </summary>
public sealed class Reindeer : RoleBase, IKiller, IAdditionalWinner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Reindeer),
            player => new Reindeer(player),
            CustomRoles.Reindeer,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 2200,
            SetupOptionItem,
            "トナカイ",
            "#c0392b",
            countType: CountTypes.Crew
        );
    public Reindeer(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        state = State.Normal;
        santaId = byte.MaxValue;
        regretPending = false;
        restoreAfterMeeting = false;
        regretLeft = OptionRegretSeconds.GetFloat();
        Instances.Add(this);
    }
    public override void OnDestroy() => Instances.Remove(this);

    private static OptionItem OptionAwakenKillCooldown;
    private static OptionItem OptionRegretKillCooldown;
    private static OptionItem OptionRegretSeconds;
    private static OptionItem OptionSantaFollow;
    enum OptionName
    {
        ReindeerAwakenKillCooldown,
        ReindeerRegretKillCooldown,
        ReindeerRegretSeconds,
        ReindeerSantaFollow,
    }

    private static void SetupOptionItem()
    {
        OptionAwakenKillCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.ReindeerAwakenKillCooldown, new(0f, 180f, 1f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRegretKillCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.ReindeerRegretKillCooldown, new(0f, 180f, 1f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRegretSeconds = FloatOptionItem.Create(RoleInfo, 12, OptionName.ReindeerRegretSeconds, new(5f, 180f, 1f), 60f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSantaFollow = BooleanOptionItem.Create(RoleInfo, 13, OptionName.ReindeerSantaFollow, true, false);
    }

    private enum State { Normal, Awakened, Regret }
    private static readonly List<Reindeer> Instances = new();
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【トナカイ】");

    private State state;
    /// <summary>覚醒させたサンタ</summary>
    private byte santaId;
    /// <summary>会議中にサンタが死んだので、会議の後に後悔になる</summary>
    private bool regretPending;
    /// <summary>会議の後にキルボタンを出し直す</summary>
    private bool restoreAfterMeeting;
    /// <summary>後悔: 自爆までの残り秒数(キルすると戻る)</summary>
    private float regretLeft;
    private int lastShownSecond = -1;

    private bool CanKillNow => state != State.Normal;

    // ───── キル ─────
    public bool IsKiller => CanKillNow;
    public bool CanUseKillButton() => Player.IsAlive() && CanKillNow;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown()
        => state == State.Regret ? OptionRegretKillCooldown.GetFloat() : OptionAwakenKillCooldown.GetFloat();

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        if (!CanKillNow) info.DoKill = false;
    }
    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        if (state == State.Regret)
        {
            regretLeft = OptionRegretSeconds.GetFloat(); // キルしたので数え直す
            lastShownSecond = -1;
        }
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // キルできるようになって本人の画面がインポスターになっても、視界はクルーのまま
        opt.SetVision(false);
    }

    /// <summary>キルボタンを出す(本人の画面でだけインポスターにする)。ホストはキルボタンを MOD が出すので変えない</summary>
    private void ApplyKillerView()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !CanKillNow) return;
        var clientId = Player.GetClientId();
        if (clientId != -1 && !Player.AmOwner)
        {
            foreach (var target in Main.AllAlivePlayerControls)
            {
                if (target.PlayerId == Player.PlayerId) continue;
                if (target.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true) continue;
                if (target.GetCustomRole().GetRoleTypes() is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper)
                    target.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
            }
            Player.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
        }
        Player.ResetKillCooldown();
        Player.MarkDirtySettings();
        _ = new LateTask(() =>
        {
            if (Player != null && Player.IsAlive() && CanKillNow && GameStates.IsInTask) Player.SetKillCooldown();
        }, 0.3f, "Reindeer.KillCooldown");
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── 覚醒(サンタのプレゼント) ─────
    /// <summary>サンタがキルボタン(プレゼント)を押した相手が覚醒前のトナカイなら覚醒させて true</summary>
    public static bool TryAwakenByGift(PlayerControl santa, PlayerControl target)
    {
        if (target?.GetRoleClass() is not Reindeer reindeer || reindeer.state != State.Normal || !target.IsAlive()) return false;
        reindeer.state = State.Awakened;
        reindeer.santaId = santa.PlayerId;
        PlayerState.GetByPlayerId(target.PlayerId).SetCountType(CountTypes.Reindeer);
        // プレゼントしたサンタもトナカイ側になる(元の勝利条件は無くなる)
        PlayerState.GetByPlayerId(santa.PlayerId).SetCountType(CountTypes.Reindeer);
        // サンタのタスクをタスク勝利の数から外す
        GameData.Instance?.RecomputeTaskCounts();
        Logger.Info($"{santa.GetNameWithRole()} のプレゼントで {target.GetNameWithRole()} が覚醒", nameof(Reindeer));
        Utils.SendMessageAutoSplit("トナカイにプレゼントを配ったようだ", true, Utils.ColorString(Utils.GetRoleColor(CustomRoles.Santa), "【サンタ】"), santa.PlayerId);
        Utils.SendMessageAutoSplit("サンタからプレゼントをもらい、覚醒した！\nキルできるようになった。サンタと一緒に勝利を目指そう。", true, Title, target.PlayerId);
        reindeer.ApplyKillerView();
        Utils.NotifyRoles(ForceLoop: true);
        return true;
    }

    // ───── 死亡: サンタの後追い / 後悔 ─────
    /// <summary>誰かが死んだ時に呼ぶ(キルは CustomRoleManager、追放は MeetingHudPatch)</summary>
    public static void OnPlayerDead(byte deadId, bool isMeeting)
    {
        if (!AmongUsClient.Instance.AmHost || Instances.Count == 0) return;
        var dead = Utils.GetPlayerById(deadId);
        if (dead == null) return;

        // 覚醒したトナカイが死んだ: プレゼントしたサンタが後追い
        if (dead.GetRoleClass() is Reindeer reindeer && reindeer.state == State.Awakened && OptionSantaFollow.GetBool())
        {
            var santa = Utils.GetPlayerById(reindeer.santaId);
            if (santa != null && santa.IsAlive())
            {
                Logger.Info($"{santa.GetNameWithRole()} : トナカイが死んだので後追い", nameof(Reindeer));
                if (isMeeting) MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.FollowingSuicide, santa.PlayerId);
                else
                {
                    PlayerState.GetByPlayerId(santa.PlayerId).DeathReason = CustomDeathReason.FollowingSuicide;
                    santa.RpcMurderPlayer(santa);
                }
            }
        }

        // サンタが全員死んだ: 覚醒前のトナカイは後悔する
        if (dead.Is(CustomRoles.Santa) && !Main.AllAlivePlayerControls.Any(pc => pc.PlayerId != deadId && pc.Is(CustomRoles.Santa)))
        {
            foreach (var r in Instances.ToArray())
            {
                if (r.Player == null || !r.Player.IsAlive() || r.state != State.Normal) continue;
                if (isMeeting || !GameStates.IsInTask) r.regretPending = true;
                else r.StartRegret();
            }
        }
    }

    private void StartRegret()
    {
        if (state != State.Normal || !Player.IsAlive()) return;
        state = State.Regret;
        regretLeft = OptionRegretSeconds.GetFloat();
        lastShownSecond = -1;
        PlayerState.GetByPlayerId(Player.PlayerId).SetCountType(CountTypes.Reindeer);
        Logger.Info($"{Player.GetNameWithRole()} : サンタが死んだので後悔(キルできるが、{regretLeft}秒キルしないと自爆)", nameof(Reindeer));
        Utils.SendMessageAutoSplit($"サンタが死んでしまった…\nキルできるようになったが、{regretLeft:0}秒キルしないと自爆する。", true, Title, Player.PlayerId);
        ApplyKillerView();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || state != State.Regret || !Player.IsAlive()) return;
        if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
        regretLeft -= Time.fixedDeltaTime;
        if (regretLeft <= 0f)
        {
            Logger.Info($"{Player.GetNameWithRole()} : キルしなかったので自爆", nameof(Reindeer));
            MyState.DeathReason = CustomDeathReason.Suicide;
            Player.RpcMurderPlayer(Player);
            return;
        }
        var shown = Mathf.CeilToInt(regretLeft);
        if (shown != lastShownSecond)
        {
            lastShownSecond = shown;
            Utils.NotifyRoles(SpecifySeer: Player);
        }
    }

    // ───── 会議 ─────
    // 会議の間はクルーに戻しておく(暗転対策で身代わりのインポスターを見せるので、
    // 本人の画面でインポスターのままだと身代わりが仲間に見えたり、追放の後に暗転したりする)。会議の後に戻す
    public override void OnStartMeeting()
    {
        restoreAfterMeeting = CanKillNow;
        if (!AmongUsClient.Instance.AmHost || !CanKillNow || !Player.IsAlive() || Player.AmOwner) return;
        var clientId = Player.GetClientId();
        if (clientId != -1) Player.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
    }
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || (!restoreAfterMeeting && !regretPending)) return;
        // 会議の後の処理は 2 回呼ばれる。暗転対策の役職の戻しが終わってから
        _ = new LateTask(() =>
        {
            if (Player == null || !Player.IsAlive()) return;
            if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
            if (regretPending)
            {
                regretPending = false;
                StartRegret();
                return;
            }
            if (!restoreAfterMeeting) return;
            restoreAfterMeeting = false;
            ApplyKillerView();
        }, 1.5f, "Reindeer.AfterMeeting");
    }

    // ───── 表示 ─────
    /// <summary>サンタが誰か分かる</summary>
    public override void OverrideDisplayRoleNameAsSeer(PlayerControl seen, bool isMeeting, ref bool enabled, ref string roleText)
    {
        if (seen != null && seen.Is(CustomRoles.Santa)) enabled = true;
    }

    public override string GetProgressText(bool comms = false) => state switch
    {
        State.Awakened => Utils.ColorString(RoleInfo.RoleColor, "(覚醒)"),
        State.Regret => Utils.ColorString(Palette.ImpostorRed, "(後悔)"),
        _ => "",
    };

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || isForMeeting || state != State.Regret || !Player.IsAlive()) return "";
        return Utils.ColorString(Palette.ImpostorRed, $"キルしないと自爆まで あと{Mathf.Max(lastShownSecond, 0)}秒");
    }

    /// <summary>もう覚醒・後悔しているトナカイか(サンタがプレゼントしても何も起きない)</summary>
    public static bool IsAlreadyChanged(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Reindeer r && r.state != State.Normal;
    /// <summary>キルできる状態か(本人の画面でインポスターになっている)</summary>
    public static bool IsKillerNow(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Reindeer r && r.CanKillNow && pc.IsAlive();
    /// <summary>占い・霊媒の判定でインポスターと出るか(覚醒・後悔の後。死んでいても)</summary>
    public static bool JudgedAsImpostor(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Reindeer r && r.state != State.Normal;
    /// <summary>占い・霊媒の陣営の判定でクルーと出るか(覚醒前)</summary>
    public static bool JudgedAsCrew(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Reindeer r && r.state == State.Normal;

    // ───── 勝利 ─────
    /// <summary>覚醒前: クルーの勝利に追加勝利</summary>
    public bool CheckWin(ref CustomRoles winnerRole)
        => state == State.Normal && CustomWinnerHolder.WinnerTeam == CustomWinner.Crewmate;

    /// <summary>
    /// ゲーム終了時に呼ぶ。トナカイの勝利ならトナカイ側(覚醒・後悔したトナカイと、プレゼントしたサンタ)を勝者にする。
    /// ほかの勝利なら、トナカイ側になったサンタは勝てない(元の勝利条件は無くなる)
    /// </summary>
    public static void OnGameEnd(CustomWinner winner)
    {
        foreach (var pc in Main.AllPlayerControls)
        {
            if (!pc.Is(CountTypes.Reindeer)) continue;
            if (winner == CustomWinner.Reindeer) CustomWinnerHolder.WinnerIds.Add(pc.PlayerId);
            else if (pc.Is(CustomRoles.Santa))
            {
                CustomWinnerHolder.WinnerIds.Remove(pc.PlayerId);
                CustomWinnerHolder.CantWinPlayerIds.Add(pc.PlayerId);
            }
        }
    }
}
