using System.Collections.Generic;
using AmongUs.GameOptions;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;
public sealed class Nimrod : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Nimrod),
            player => new Nimrod(player),
            CustomRoles.Nimrod,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 1300,
            null,
            "ニムロッド",
            "#9fcc5b"
        );
    public Nimrod(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        playerIdList = new();
        ExecutionMeetingPlayerId = byte.MaxValue;
    }
    public override void OnDestroy()
    {
        playerIdList.Clear();
    }

    public static List<byte> playerIdList = new();
    private static byte ExecutionMeetingPlayerId = byte.MaxValue;

    public override void Add()
    {
        playerIdList.Add(Player.PlayerId);
    }
    public static bool IsExecutionMeeting()
        => ExecutionMeetingPlayerId != byte.MaxValue
        // TOH_Zero: ニムロッド会議の途中で試合が終わると解除されずに残るので、試合中で本人がまだこの役職の時だけ
        && GameStates.IsInGame && Utils.GetPlayerById(ExecutionMeetingPlayerId)?.Is(CustomRoles.Nimrod) == true;

    /// <summary>
    /// 追放画面(とその後の役職の戻し)が終わってから action を 1 回だけ実行する。
    /// 決まった秒数で待つと、追放画面が長引いた時に追放画面の途中で会議が始まり、
    /// 追放画面の終わりの処理(AfterMeetingTasks)でニムロッド会議がすぐ終わって本人が死んでしまう
    /// </summary>
    public static void RunAfterExileScreen(System.Action action, string name, float settledFor = 0f)
    {
        _ = new LateTask(() =>
        {
            if (!GameStates.IsInGame || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
            if (MeetingHud.Instance != null || ExileController.Instance != null || !GameStates.IsInTask)
            {
                RunAfterExileScreen(action, name, 0f);
                return;
            }
            // タスクフェイズになってから 2 秒待つ(暗転対策の戻し・追放後の死亡処理が終わるまで)
            if (settledFor < 2f)
            {
                RunAfterExileScreen(action, name, settledFor + 0.3f);
                return;
            }
            action();
        }, 0.3f, name);
    }

    public static NetworkedPlayerInfo VoteChange(NetworkedPlayerInfo Exiled)
    {
        if (Exiled == null || !playerIdList.Contains(Exiled.PlayerId)) return Exiled;
        // 人狼モードでは、追放された時のニムロッド会議は無い(代わりに会議中に自投票 → 投票で撃つ)
        if (Modules.WerewolfMode.InGame) return Exiled;

        // 会議終了後にニムロッド会議を開く
        RunAfterExileScreen(() =>
        {
            if (!Exiled.IsDead)
            {
                // ニムロッド会議
                ExecutionMeetingPlayerId = Exiled.PlayerId;
                Logger.Info($"{Utils.GetPlayerById(ExecutionMeetingPlayerId).GetNameWithRole()} : ニムロッド会議", "Nimrod");
                // バニラ側の表示更新
                Utils.NotifyRoles(true, ForceLoop: true);

                if (Exiled.Object.AmOwner)
                {                  
                    Exiled.Object.CmdReportDeadBody(null);
                }
                else
                {
                    Exiled.Object.ReportDeadBodyForced(null);
                }
            }
        }, "NimrodExiled");

        // 一旦誰も追放されずに終わる
        return null;
    }
    public override (byte? votedForId, int? numVotes, bool doVote) ModifyVote(byte voterId, byte sourceVotedForId, bool isIntentional)
    {
        // 既定値
        var (votedForId, numVotes, doVote) = base.ModifyVote(voterId, sourceVotedForId, isIntentional);
        var baseVote = (votedForId, numVotes, doVote);
        if (ExecutionMeetingPlayerId != Player.PlayerId || voterId != Player.PlayerId)
        {
            return baseVote;
        }

        // 誰かに投票していたら、その人を追放する
        if (sourceVotedForId <= 15)
        {
            Utils.GetPlayerById(sourceVotedForId).SetRealKiller(Player);
            PlayerState.GetByPlayerId(sourceVotedForId).DeathReason = CustomDeathReason.Execution;
            Logger.Info($"{Utils.GetPlayerById(ExecutionMeetingPlayerId).GetNameWithRole()} : ニムロッド追放→{Utils.GetPlayerById(sourceVotedForId).GetNameWithRole()}", "Nimrod");
        }
        // 会議の強制終了
        MeetingVoteManager.Instance.ClearAndExile(Player.PlayerId, sourceVotedForId);
        return (votedForId, numVotes, false);
    }
    public override void AfterMeetingTasks()
    {
        if (!IsExecutionMeeting()) return;

        // ニムロッド会議終了の共通処理
        FinishNimrodMeeting();
    }
    private static void FinishNimrodMeeting()
    {
        // 自身は死亡する
        MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Vote, ExecutionMeetingPlayerId);
        // ニムロッド会議を解除する
        Logger.Info($"{Utils.GetPlayerById(ExecutionMeetingPlayerId).GetNameWithRole()} : ニムロッド会議の解除", "Nimrod");
        ExecutionMeetingPlayerId = byte.MaxValue;
    }

    public override void OnStartMeeting()
    {
        if (!IsExecutionMeeting()) return;

        Utils.SendMessageAutoSplit(Translator.GetString("IsNimrodMeetingText"),
            true, $"<color={RoleInfo.RoleColorCode}>{Translator.GetString("IsNimrodMeetingTitle")}</color>");
    }
    public static (string, int) AddMeetingDisplay()
    {
        if (!IsExecutionMeeting()) return ("", 0);

        string text = Translator.GetString("MDisplay.NimrodTitle").Color(RoleInfo.RoleColor);
        text += "\n";
        return (text, 1);
    }
}
