using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.AddOns.Common;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// デプラバー / DepriveLover (TOH_Zero)
/// ・判定はニュートラル、人数のカウントはクルー。自分だけでは勝てない(ラバーズになるか、変化した役職で勝つ)
/// ・愛の強奪: 会議で自投票してから投票した人がラバーズなら、その人のラバーズの相手を奪って自分がラバーズになる。
///   元の相手は会議の後に死ぬ(自殺)。ラバーズでなければ失敗し、会議の後に「失敗時の変化役職」に変わる
/// ・使えるのは 1 回だけ。ラバーズが出る試合でだけ出る(RoleAssignManager)
/// </summary>
public sealed class DepriveLover : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(DepriveLover),
            player => new DepriveLover(player),
            CustomRoles.DepriveLover,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 2600,
            SetupOptionItem,
            "デプラバー",
            "#c2185b",
            countType: CountTypes.Crew
        );
    public DepriveLover(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        used = false;
        selecting = false;
        changeTo = null;
        changeDone = false;
    }

    private static OptionItem OptionChangeRole;
    private static OptionItem OptionDeadLoverWin;
    enum OptionName
    {
        DepriveLoverChangeRole,
        DepriveLoverDeadLoverWin,
    }
    /// <summary>失敗した時に変わる役職(設定の並び順)</summary>
    public static readonly CustomRoles[] ChangeRoles =
    {
        CustomRoles.Opportunist, CustomRoles.Neet, CustomRoles.Jester, CustomRoles.Scarlet,
    };

    private static void SetupOptionItem()
    {
        OptionChangeRole = StringOptionItem.Create(RoleInfo, 10, OptionName.DepriveLoverChangeRole, ChangeRoles.Select(r => r.ToString()).ToArray(), 0, false);
        OptionDeadLoverWin = BooleanOptionItem.Create(RoleInfo, 11, OptionName.DepriveLoverDeadLoverWin, true, false);
    }

    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【デプラバー】");
    /// <summary>ラバーズを奪われて死んだ人(ラバーズが勝った時に一緒に勝てる)</summary>
    private static readonly HashSet<byte> DeprivedLovers = new();

    private bool used;
    private bool selecting;
    /// <summary>会議の後に変わる役職</summary>
    private CustomRoles? changeTo;
    private bool changeDone;

    [GameModuleInitializer]
    public static void Init() => DeprivedLovers.Clear();

    /// <summary>ラバーズが出る試合か(ラバーズの属性が出る・純愛者が出る)。RoleAssignManager で出すかを決める</summary>
    public static bool CanAssign(IEnumerable<CustomRoles> assignRoles)
        => (CustomRoles.Lovers.IsEnable() && !CustomRoles.PlatonicLover.IsEnable())
        || assignRoles.Contains(CustomRoles.PlatonicLover);

    // ───── 会議: 自投票 → 投票した人のラバーズを奪う ─────
    private bool CanUse => Player.IsAlive() && !used && !Player.Is(CustomRoles.Lovers);

    public override void OnStartMeeting()
    {
        selecting = false;
        if (!AmongUsClient.Instance.AmHost || !CanUse) return;
        _ = new LateTask(() =>
        {
            if (!GameStates.IsMeeting || Player == null || !CanUse) return;
            Utils.SendMessageAutoSplit("自投票してから誰かに投票すると、愛の強奪を使えます。\nラバーズなら相手を奪ってあなたがラバーズに、そうでなければ失敗して役職が変わります。", true, Title, Player.PlayerId);
        }, 5f, "DepriveLover.Guide");
    }

    public override bool CheckVoteAsVoter(PlayerControl votedFor)
    {
        if (!CanUse) return true;
        if (selecting)
        {
            selecting = false;
            if (votedFor == null)
            {
                Utils.SendMessageAutoSplit("愛の強奪をやめました。", true, Title, Player.PlayerId);
                return false;
            }
            if (votedFor.PlayerId == Player.PlayerId) return true; // もう一度自投票したら普通の自投票
            used = true;
            if (votedFor.Is(CustomRoles.Lovers)) Deprive(votedFor);
            else Fail(votedFor);
            Utils.NotifyRoles(isForMeeting: true, NoCache: true);
            return false;
        }
        if (votedFor != null && votedFor.PlayerId == Player.PlayerId)
        {
            selecting = true;
            Utils.SendMessageAutoSplit("ラバーズを奪う相手に投票してください。\n(スキップでやめる・もう一度自投票すると普通の自投票になる)", true, Title, Player.PlayerId);
            return false;
        }
        return true;
    }

    /// <summary>成功: target の相手をラバーズから外して会議の後に死なせ、自分が target のラバーズになる</summary>
    private void Deprive(PlayerControl target)
    {
        var formers = Lovers.playersList.Where(p => p != null && p.PlayerId != target.PlayerId).ToList();
        var doro = target.Is(CustomRoles.DoroLovers);
        foreach (var former in formers)
        {
            var state = PlayerState.GetByPlayerId(former.PlayerId);
            state.RemoveSubRole(CustomRoles.Lovers);
            state.RemoveSubRole(CustomRoles.DoroLovers);
            Lovers.playersList.Remove(former);
            DeprivedLovers.Add(former.PlayerId);
            if (former.IsAlive()) MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, former.PlayerId);
            Utils.SendMessageAutoSplit($"{target.GetRealName(true)} との愛を奪われてしまった…\n会議の後に死んでしまう。", true, Title, former.PlayerId);
        }
        Player.RpcSetCustomRole(CustomRoles.Lovers);
        if (doro) Player.RpcSetCustomRole(CustomRoles.DoroLovers);
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} のラバーズを奪った (元の相手: {string.Join(",", formers.Select(p => p.GetNameWithRole()))})", nameof(DepriveLover));
        Utils.SendMessageAutoSplit($"愛の強奪に成功！\n{target.GetRealName(true)} とラバーズになった。\nもう一度投票できます。", true, Title, Player.PlayerId);
        Utils.SendMessageAutoSplit($"{Player.GetRealName(true)} に心を奪われ、新しいラバーズになった。", true, Title, target.PlayerId);
    }

    /// <summary>失敗: 会議の後に設定の役職に変わる</summary>
    private void Fail(PlayerControl target)
    {
        changeTo = ChangeRoles[OptionChangeRole.GetValue()];
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} はラバーズではなかった。会議の後に {changeTo} に変わる", nameof(DepriveLover));
        Utils.SendMessageAutoSplit(
            $"{target.GetRealName(true)} はラバーズではなかった…\n会議の後、{Utils.ColorString(Utils.GetRoleColor(changeTo.Value), Utils.GetRoleName(changeTo.Value))} に変わります。\nもう一度投票できます。",
            true, Title, Player.PlayerId);
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || changeTo == null || changeDone) return;
        changeDone = true;
        var role = changeTo.Value;
        var player = Player;
        // 会議の後の処理は 2 回呼ばれる。暗転対策の役職の戻しが終わってから変える
        _ = new LateTask(() =>
        {
            if (player == null || !GameStates.IsInGame || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
            ChangeRole(player, role);
        }, 1.5f, "DepriveLover.ChangeRole");
    }

    /// <summary>役職を変える。本人の画面でだけキルボタンが出る役職(スカーレット)なら、本人の画面の役職も変える</summary>
    private static void ChangeRole(PlayerControl player, CustomRoles role)
    {
        Logger.Info($"{player.GetNameWithRole()} : {role} に変わった", nameof(DepriveLover));
        player.RpcSetCustomRole(role);
        var info = role.GetRoleInfo();
        var clientId = player.GetClientId();
        // ホストの画面の役職は全員に送られるので変えない(キルボタンは MOD が出す)
        if (info?.IsDesyncImpostor == true && player.IsAlive() && !player.AmOwner && clientId != -1)
        {
            foreach (var target in Main.AllAlivePlayerControls)
            {
                if (target.PlayerId == player.PlayerId) continue;
                if (target.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true) continue;
                // 本物のインポスターを、本人の画面でクルーに見せる(仲間に見えないように)
                if (target.GetCustomRole().GetRoleTypes() is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper)
                    target.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
            }
            player.RpcSetRoleDesync(info.BaseRoleType?.Invoke() ?? RoleTypes.Impostor, clientId);
        }
        player.ResetKillCooldown();
        player.MarkDirtySettings();
        if (player.IsAlive())
            Utils.SendMessageAutoSplit($"あなたは {Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))} になった。", true, Title, player.PlayerId);
        Utils.NotifyRoles();
    }

    /// <summary>
    /// 試合が終わった時(CheckGameEndPatch)。ラバーズが勝っていて設定がオンなら、ラバーズを奪われて死んだ人も勝ちにする
    /// </summary>
    public static void OnGameEnd()
    {
        if (DeprivedLovers.Count == 0 || OptionDeadLoverWin?.GetBool() != true) return;
        if (CustomWinnerHolder.WinnerTeam != CustomWinner.Lovers && !CustomWinnerHolder.AdditionalWinnerRoles.Contains(CustomRoles.Lovers)) return;
        foreach (var id in DeprivedLovers)
        {
            if (CustomWinnerHolder.WinnerIds.Add(id))
                Logger.Info($"ラバーズを奪われた {Utils.GetPlayerById(id)?.GetNameWithRole()} もラバーズと一緒に勝利", nameof(DepriveLover));
        }
    }

    public override string GetProgressText(bool comms = false)
        => used || !Player.IsAlive() ? "" : Utils.ColorString(RoleInfo.RoleColor, "♡");
}
