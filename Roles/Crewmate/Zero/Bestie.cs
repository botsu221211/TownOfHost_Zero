using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// ベスティー / Bestie (TOH_Zero)
/// ・会議で自投票してから投票した人を「親友」にする。親友がクルー陣営でなければ自爆(会議の後)
/// ・親友がキルされると、キルボタン(クールダウンなし)が付き、キルした人に自分にだけ見える印が付く(方向も分かる)
///   印の人をキルすると仇討ち成功(キルボタンは無くなり、親友と印の人の役職が分かる)
///   仇討ちの前に会議が開かれる・印の人が死ぬと失敗。失敗すると会議の始まりに後追い
/// ・親友の死体は誰も通報できない
/// </summary>
public sealed class Bestie : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Bestie),
            player => new Bestie(player),
            CustomRoles.Bestie,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 2500,
            SetupOptionItem,
            "ベスティー",
            "#520101"
        );
    public Bestie(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        friendId = byte.MaxValue;
        killerId = byte.MaxValue;
        state = State.None;
        selecting = false;
        arrow = "";
        Instances.Add(this);
        if (Instances.Count == 1)
        {
            CustomRoleManager.OnMurderPlayerOthers.Add(OnMurderPlayerOthers);
            CustomRoleManager.MarkOthers.Add(GetMarkOthers);
        }
    }
    public override void OnDestroy()
    {
        Instances.Remove(this);
        if (Instances.Count == 0)
        {
            CustomRoleManager.OnMurderPlayerOthers.Remove(OnMurderPlayerOthers);
            CustomRoleManager.MarkOthers.Remove(GetMarkOthers);
        }
    }

    private static OptionItem OptionKnowEachOther;
    private static OptionItem OptionFollowNonKill;
    private static OptionItem OptionArrowInterval;
    enum OptionName
    {
        BestieKnowEachOther,
        BestieFollowNonKill,
        BestieArrowInterval,
    }
    private static readonly string[] FollowTexts = { "BestieFollow", "BestieNothing" };

    private static void SetupOptionItem()
    {
        OptionKnowEachOther = BooleanOptionItem.Create(RoleInfo, 10, OptionName.BestieKnowEachOther, true, false);
        OptionFollowNonKill = StringOptionItem.Create(RoleInfo, 11, OptionName.BestieFollowNonKill, FollowTexts, 0, false);
        OptionArrowInterval = IntegerOptionItem.Create(RoleInfo, 12, OptionName.BestieArrowInterval, new(0, 10, 1), 5, false)
            .SetValueFormat(OptionFormat.Seconds);
        // ベスティーのタスクを置き換える(初期値: オン・通常 2・ロング 2・ショート 3)
        Options.OverrideTasksData.Create(RoleInfo, 20, defaults: (true, 2, 2, 3));
    }

    private enum State { None, Revenge, Success, Failed }
    private static readonly List<Bestie> Instances = new();
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【ベスティー】");
    private const string FriendMark = "♥";
    private const string KillerMark = "◎";

    private byte friendId;
    private byte killerId;
    private State state;
    private bool selecting;
    /// <summary>失敗したので、次の会議の始まりに後追いする</summary>
    private bool dieAtMeeting;
    private string arrow;
    private float arrowTimer;

    private bool HasFriend => friendId != byte.MaxValue;

    // ───── キル(仇討ち) ─────
    public bool IsKiller => state == State.Revenge;
    public bool CanUseKillButton() => Player.IsAlive() && state == State.Revenge;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => 0f;
    public bool OverrideKillButtonText(out string text)
    {
        text = "仇討ち";
        return true;
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        // 仇討ちできるのは印の人だけ
        if (state != State.Revenge || info.AttemptTarget?.PlayerId != killerId) info.DoKill = false;
    }
    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (info.IsSuicide || state != State.Revenge || info.AttemptTarget?.PlayerId != killerId) return;
        state = State.Success;
        Logger.Info($"{Player.GetNameWithRole()} : 仇討ち成功", nameof(Bestie));
        SetKillerView(false);
        var friend = Utils.GetPlayerById(friendId);
        var killer = Utils.GetPlayerById(killerId);
        Utils.SendMessageAutoSplit(
            $"仇討ち成功！\n親友 {friend?.GetRealName(true)} は {RoleName(friend)}、\n{killer?.GetRealName(true)} は {RoleName(killer)} でした。",
            true, Title, Player.PlayerId);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    private static string RoleName(PlayerControl pc)
        => pc == null ? "?" : Utils.ColorString(Utils.GetRoleColor(pc.GetCustomRole()), Utils.GetRoleName(pc.GetCustomRole()));

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // キルできるようになって本人の画面がインポスターになっても、視界はクルーのまま
        opt.SetVision(false);
    }

    /// <summary>本人の画面でだけインポスターにして、キルボタンを出す/消す。ホストはキルボタンを MOD が出すので変えない</summary>
    private void SetKillerView(bool on)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        var clientId = Player.GetClientId();
        if (clientId != -1 && !Player.AmOwner && Player.IsAlive())
        {
            if (on)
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
            else Player.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
        }
        Player.ResetKillCooldown();
        Player.MarkDirtySettings();
        if (on)
            _ = new LateTask(() =>
            {
                if (Player != null && Player.IsAlive() && state == State.Revenge && GameStates.IsInTask) Player.SetKillCooldown(0.1f);
            }, 0.3f, "Bestie.KillCooldown");
    }

    /// <summary>キルできる状態か(本人の画面でインポスターになっている)</summary>
    public static bool IsKillerNow(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Bestie b && b.state == State.Revenge && pc.IsAlive();

    // ───── 会議: 自投票 → 投票した人を親友にする ─────
    public override void OnStartMeeting()
    {
        selecting = false;
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || HasFriend) return;
        _ = new LateTask(() =>
        {
            if (!GameStates.IsMeeting || Player == null || !Player.IsAlive() || HasFriend) return;
            Utils.SendMessageAutoSplit("自投票してから誰かに投票すると、その人を親友にできます(クルー陣営でないと自爆)。", true, Title, Player.PlayerId);
        }, 5f, "Bestie.Guide");
    }

    public override bool CheckVoteAsVoter(PlayerControl votedFor)
    {
        if (!Player.IsAlive() || HasFriend) return true;
        if (selecting)
        {
            selecting = false;
            if (votedFor == null)
            {
                Utils.SendMessageAutoSplit("親友の指定をやめました。", true, Title, Player.PlayerId);
                return false;
            }
            if (votedFor.PlayerId == Player.PlayerId) return true; // もう一度自投票したら普通の自投票
            friendId = votedFor.PlayerId;
            Logger.Info($"{Player.GetNameWithRole()} が {votedFor.GetNameWithRole()} を親友にした", nameof(Bestie));
            if (votedFor.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Crewmate)
            {
                Logger.Info($"{Player.GetNameWithRole()} : 親友がクルー陣営でないので自爆", nameof(Bestie));
                MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, Player.PlayerId);
                Utils.SendMessageAutoSplit($"{votedFor.GetRealName(true)} はクルー陣営ではなかった…\n会議の後に自爆します。", true, Title, Player.PlayerId);
            }
            else
            {
                Utils.SendMessageAutoSplit($"{votedFor.GetRealName(true)} を親友にしました。\nもう一度投票できます。", true, Title, Player.PlayerId);
                if (OptionKnowEachOther.GetBool())
                    Utils.SendMessageAutoSplit($"{Player.GetRealName(true)} があなたの親友(ベスティー)になりました。", true, Title, votedFor.PlayerId);
            }
            Utils.NotifyRoles(isForMeeting: true, NoCache: true);
            return false;
        }
        if (votedFor != null && votedFor.PlayerId == Player.PlayerId)
        {
            selecting = true;
            Utils.SendMessageAutoSplit("親友にする人に投票してください。\n(スキップでやめる・もう一度自投票すると普通の自投票になる)", true, Title, Player.PlayerId);
            return false;
        }
        return true;
    }

    // ───── 誰かが死んだ時 ─────
    private static void OnMurderPlayerOthers(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        var (killer, target) = info.AttemptTuple;
        if (target == null) return;
        // 自分で自分をキルした形でも、本当の犯人が別にいる時(ブリザードの結晶・波動砲など)は、その人のキルとして扱う
        if (killer == null || killer.PlayerId == target.PlayerId)
        {
            var real = PlayerState.GetByPlayerId(target.PlayerId)?.RealKiller ?? (System.DateTime.MinValue, byte.MaxValue);
            if (real.Item1 != System.DateTime.MinValue && real.Item2 != byte.MaxValue && real.Item2 != target.PlayerId)
            {
                var realKiller = Utils.GetPlayerById(real.Item2);
                if (realKiller != null) killer = realKiller;
            }
        }
        foreach (var b in Instances.ToArray())
        {
            if (b.Player == null) continue;
            // 親友が死んだ
            if (target.PlayerId == b.friendId)
            {
                // 親友の死体は誰も通報できない
                if (!ReportDeadBodyPatch.CannotReportByDeadBodyList.Contains(target.PlayerId))
                    ReportDeadBodyPatch.CannotReportByDeadBodyList.Add(target.PlayerId);
                if (!b.Player.IsAlive() || b.state != State.None) continue;
                if (killer == null || killer.PlayerId == target.PlayerId)
                    b.OnFriendDiedNotByKill(info.IsMeeting);
                else
                    b.StartRevenge(killer, info.IsMeeting);
                continue;
            }
            // 印の人がベスティー以外の理由で死んだ: 失敗
            if (target.PlayerId == b.killerId && b.state == State.Revenge && killer?.PlayerId != b.Player.PlayerId)
                b.Fail("印の人がほかの理由で死んだ");
        }
    }

    /// <summary>追放で誰かが死んだ時に呼ぶ(MeetingHudPatch)</summary>
    public static void OnExiled(byte playerId)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (var b in Instances.ToArray())
        {
            if (b.Player == null || !b.Player.IsAlive()) continue;
            if (playerId == b.friendId && b.state == State.None) b.OnFriendDiedNotByKill(true);
            // 印の人が追放された: 仇を討てなかった
            if (playerId == b.killerId && b.state == State.Revenge) b.Fail("印の人が追放された");
        }
    }

    /// <summary>会議中に親友がキルされた時は、会議の後からキルボタンを出す</summary>
    private bool viewAfterMeeting;

    private void StartRevenge(PlayerControl killer, bool inMeeting)
    {
        state = State.Revenge;
        killerId = killer.PlayerId;
        arrow = "";
        arrowTimer = 0f;
        Logger.Info($"{Player.GetNameWithRole()} : 親友が {killer.GetNameWithRole()} にキルされた。仇討ち開始{(inMeeting ? "(会議の後から)" : "")}", nameof(Bestie));
        if (inMeeting || !GameStates.IsInTask) viewAfterMeeting = true;
        else SetKillerView(true);
        Utils.SendMessageAutoSplit($"親友がキルされた…！\n印(◎)の付いた人が犯人です。{(viewAfterMeeting ? "この会議の後、" : "")}次の会議までに仇を討ってください。", true, Title, Player.PlayerId);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !viewAfterMeeting) return;
        // 会議の後の処理は 2 回呼ばれる。暗転対策の役職の戻しが終わってから
        _ = new LateTask(() =>
        {
            if (!viewAfterMeeting || Player == null || !Player.IsAlive()) return;
            if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
            viewAfterMeeting = false;
            if (state == State.Revenge) SetKillerView(true);
        }, 1.5f, "Bestie.AfterMeeting");
    }

    private void OnFriendDiedNotByKill(bool isMeeting)
    {
        if (OptionFollowNonKill.GetValue() != 0) return; // 何もしない
        state = State.Failed;
        Logger.Info($"{Player.GetNameWithRole()} : 親友がキル以外で死んだので後追い", nameof(Bestie));
        if (isMeeting || !GameStates.IsInTask)
            MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.FollowingSuicide, Player.PlayerId);
        else
        {
            MyState.DeathReason = CustomDeathReason.FollowingSuicide;
            Player.RpcMurderPlayer(Player);
        }
    }

    private void Fail(string reason)
    {
        if (state != State.Revenge) return;
        state = State.Failed;
        dieAtMeeting = true;
        Logger.Info($"{Player.GetNameWithRole()} : 仇討ち失敗({reason})。次の会議の始まりに後追い", nameof(Bestie));
        if (viewAfterMeeting) viewAfterMeeting = false;
        else if (GameStates.IsInTask) SetKillerView(false);
        Utils.SendMessageAutoSplit("仇を討てなかった…\n次の会議の始まりに後追いします。", true, Title, Player.PlayerId);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // 会議が開かれた: 仇討ちの途中なら失敗。失敗していたら後追い
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        if (state == State.Revenge)
        {
            state = State.Failed;
            dieAtMeeting = true;
            viewAfterMeeting = false;
            // 本人の画面をクルーに戻してから死ぬ(インポスターのまま死ぬと、本人の画面で幽霊がインポスターになる)
            SetKillerView(false);
            Logger.Info($"{Player.GetNameWithRole()} : 仇を討つ前に会議になったので失敗", nameof(Bestie));
        }
        if (!dieAtMeeting) return;
        dieAtMeeting = false;
        MyState.DeathReason = CustomDeathReason.FollowingSuicide;
        Player.RpcMurderPlayer(Player);
    }

    // ───── 方向(矢印) ─────
    private static readonly string[] Arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖", "・" };
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || state != State.Revenge || !Player.IsAlive() || !GameStates.IsInTask) return;
        arrowTimer -= Time.fixedDeltaTime;
        if (arrowTimer > 0f) return;
        var interval = OptionArrowInterval.GetInt();
        arrowTimer = interval <= 0 ? 0.25f : interval;
        var killer = Utils.GetPlayerById(killerId);
        if (killer == null || !killer.IsAlive()) return;
        var dir = killer.transform.position - Player.transform.position;
        int index;
        if (dir.magnitude < 2f) index = 8;
        else
        {
            var angle = Vector3.SignedAngle(Vector3.down, dir, Vector3.back) + 180 + 22.5;
            index = ((int)(angle / 45)) % 8;
        }
        if (Arrows[index] == arrow) return;
        arrow = Arrows[index];
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── 表示 ─────
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seer != Player) return "";
        if (seen.PlayerId == friendId) return Utils.ColorString(RoleInfo.RoleColor, FriendMark);
        if (seen.PlayerId == killerId && state == State.Revenge) return Utils.ColorString(Palette.ImpostorRed, KillerMark);
        return "";
    }

    /// <summary>設定がオンなら、親友からはベスティーに印が見える</summary>
    private static string GetMarkOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seer == null || seen == null || !OptionKnowEachOther.GetBool()) return "";
        return Instances.Any(b => b.Player == seen && b.friendId == seer.PlayerId)
            ? Utils.ColorString(RoleInfo.RoleColor, FriendMark) : "";
    }

    /// <summary>ほかの人の名前を個別に送る相手か(ベスティーと、ベスティーが分かる親友)</summary>
    public static bool NeedsOthersNames(PlayerControl seer)
        => seer != null && (seer.Is(CustomRoles.Bestie)
            || (OptionKnowEachOther?.GetBool() == true && Instances.Any(b => b.friendId == seer.PlayerId)));

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || isForMeeting || state != State.Revenge || !Player.IsAlive()) return "";
        return Utils.ColorString(Palette.ImpostorRed, $"仇討ち: 犯人は {arrow}");
    }

    /// <summary>仇討ちに成功したら、親友と印の人の役職が分かる</summary>
    public override void OverrideDisplayRoleNameAsSeer(PlayerControl seen, bool isMeeting, ref bool enabled, ref string roleText)
    {
        if (state == State.Success && seen != null && (seen.PlayerId == friendId || seen.PlayerId == killerId)) enabled = true;
    }

    public override string GetProgressText(bool comms = false) => state switch
    {
        State.Revenge => Utils.ColorString(Palette.ImpostorRed, "(仇討ち)"),
        State.Success => Utils.ColorString(RoleInfo.RoleColor, "(成功)"),
        State.Failed => Utils.ColorString(Color.gray, "(失敗)"),
        _ => HasFriend ? "" : Utils.ColorString(RoleInfo.RoleColor, "(未指定)"),
    };
}
