using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// ゼウス / Zeus (TOH_Zero)
/// 「我は全てを知っている...」
/// ・★全知全能: 最初の会議の始めに、この試合にいる役職が全部分かる。
///   タスクを設定数終えるたびに、生きている役職を設定数だけ知れる(設定回数まで)。タスクを全部終えると配り直される
/// ・△天罰: 会議中に /zeus 役職名 で役職を指定する。キルした相手が指定した役職でなければ、キルは起きず自分が死ぬ(自殺)
/// ・ペットでタスクモードと天罰(キル)モードを切り替える。天罰モードの間だけ本人の画面でキルボタンが出る
/// ・死んだ人の陣営が分かる
/// ・判定: 天罰モードはインポスター、タスクモードはクルー。カウントはゼウス
/// ・勝利: 設定数のキルをしていて、キルできる役職が全員死んだら単独勝利
/// </summary>
public sealed class Zeus : RoleBase, IKiller, ISystemTypeUpdateHook
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Zeus),
            player => new Zeus(player),
            CustomRoles.Zeus,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 2400,
            SetupOptionItem,
            "ゼウス",
            "#f5d76e",
            countType: CountTypes.Zeus
        );
    public Zeus(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.ForRecompute
    )
    {
        killMode = false;
        designated = null;
        kills = 0;
        tasksSinceReveal = 0;
        revealsLeft = OptionRevealTimes.GetInt();
        firstMeetingDone = false;
        revealedText = "";
        viewAfterMeeting = false;
    }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionRevealTasks;
    private static OptionItem OptionRevealTimes;
    private static OptionItem OptionRevealCount;
    private static OptionItem OptionRevealIncludeDead;
    private static OptionItem OptionRequiredKills;
    private static OptionItem OptionCanFixSabotage;
    private static OptionItem OptionWinPriority;
    enum OptionName
    {
        ZeusRevealTasks,
        ZeusRevealTimes,
        ZeusRevealCount,
        ZeusRevealIncludeDead,
        ZeusRequiredKills,
        ZeusCanFixSabotage,
        ZeusWinPriority,
    }

    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 1f), 25f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRevealTasks = IntegerOptionItem.Create(RoleInfo, 11, OptionName.ZeusRevealTasks, new(0, 99, 1), 5, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionRevealTimes = IntegerOptionItem.Create(RoleInfo, 12, OptionName.ZeusRevealTimes, new(0, 999, 1), 2, false, OptionRevealTasks)
            .SetValueFormat(OptionFormat.Times);
        OptionRevealCount = IntegerOptionItem.Create(RoleInfo, 13, OptionName.ZeusRevealCount, new(0, 15, 1), 2, false, OptionRevealTasks)
            .SetValueFormat(OptionFormat.Players);
        OptionRevealIncludeDead = BooleanOptionItem.Create(RoleInfo, 14, OptionName.ZeusRevealIncludeDead, false, false, OptionRevealTasks);
        OptionRequiredKills = IntegerOptionItem.Create(RoleInfo, 15, OptionName.ZeusRequiredKills, new(0, 14, 1), 3, false)
            .SetValueFormat(OptionFormat.Players);
        OptionCanFixSabotage = BooleanOptionItem.Create(RoleInfo, 16, OptionName.ZeusCanFixSabotage, false, false);
        OptionWinPriority = IntegerOptionItem.Create(RoleInfo, 17, OptionName.ZeusWinPriority, new(0, 50, 1), 20, false);
        Options.OverrideTasksData.Create(RoleInfo, 20);
    }

    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【ゼウス】");

    /// <summary>天罰(キル)モードか(false = タスクモード)。会議をまたいでも変わらない</summary>
    private bool killMode;
    /// <summary>天罰で指定した役職</summary>
    private CustomRoles? designated;
    private int kills;
    private int tasksSinceReveal;
    private int revealsLeft;
    private bool firstMeetingDone;
    /// <summary>直近の全知全能で知った役職(次の会議まで下に出す)</summary>
    private string revealedText;
    /// <summary>最初の会議で知らせた「この試合にいる役職」の一覧(/cmd zeus 一覧 で見直す)</summary>
    private string firstRolesText;
    /// <summary>会議の後に、天罰モードの見た目(本人の画面のキルボタン)を戻す</summary>
    private bool viewAfterMeeting;
    /// <summary>
    /// キルクールの残り(ホストが数える)。モードを切り替えるたびにキルクールが最初からにならないように、
    /// 天罰モードにした時はこの残りから始める
    /// </summary>
    private float killCooldownLeft = -1f;

    private int RequiredKills => OptionRequiredKills.GetInt();

    // ───── 判定・状態(ほかの役職から使う) ─────
    /// <summary>キルボタンが出ている(本人の画面でインポスター)か</summary>
    public static bool IsKillerNow(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Zeus z && z.killMode && pc.IsAlive() && !z.viewAfterMeeting;
    /// <summary>占い・霊媒でインポスターと出るか(天罰モード)</summary>
    public static bool JudgedAsImpostor(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Zeus z && z.killMode;
    /// <summary>占い・霊媒でクルーと出るか(タスクモード)</summary>
    public static bool JudgedAsCrew(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Zeus z && !z.killMode;

    // ───── キル(天罰) ─────
    public bool IsKiller => killMode;
    public bool CanUseKillButton() => Player.IsAlive() && killMode;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool OverrideKillButtonText(out string text)
    {
        text = "天罰";
        return true;
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        var target = info.AttemptTarget;
        if (target == null) return;
        if (designated == null)
        {
            // 指定する前は、キルボタンを押しても何も起きない
            info.DoKill = false;
            Logger.Info($"{Player.GetNameWithRole()} : 役職を指定していないので天罰できない", nameof(Zeus));
            Player.SetKillCooldown();
            killCooldownLeft = CalculateKillCooldown();
            return;
        }
        if (target.GetCustomRole() == designated.Value)
        {
            // 当たり: 稲妻を落としてから倒す (倒すのは少し後。ZeusBolt)
            info.DoKill = false;
            Player.SetKillCooldown();
            killCooldownLeft = CalculateKillCooldown();
            Modules.ZeusBolt.Strike(Player, target);
            return;
        }
        // 外れ: キルは起きず、自分が死ぬ
        info.DoKill = false;
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} は {designated} ではなかったので自滅", nameof(Zeus));
        // 本人の画面をクルーに戻してから死ぬ(インポスターのまま死ぬと、本人の画面で幽霊がインポスターになる)
        SetKillerView(false);
        MyState.DeathReason = CustomDeathReason.Suicide;
        Player.RpcMurderPlayer(Player);
    }
    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        kills++;
        killCooldownLeft = CalculateKillCooldown();
        Logger.Info($"{Player.GetNameWithRole()} : 天罰成功 ({kills}/{RequiredKills})", nameof(Zeus));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // 天罰モードで本人の画面がインポスターになっても、視界はクルーのまま
        opt.SetVision(false);
    }

    // ───── ペット: モードの切り替え ─────
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => 1f;
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        killMode = !killMode;
        Logger.Info($"{Player.GetNameWithRole()} : {(killMode ? "天罰モード" : "タスクモード")}", nameof(Zeus));
        SetKillerView(killMode);
        Utils.NotifyRoles(SpecifySeer: Player);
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
                // 本物のインポスター側は本人の画面でクルーに見せる(インポスター同士に見えて名前が赤くならないように)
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
        {
            // 最初(試合の始め)はキルクールいっぱいから。そのあとは残りから続ける
            if (killCooldownLeft < 0f) killCooldownLeft = CalculateKillCooldown();
            var left = Mathf.Max(killCooldownLeft, 0.1f);
            _ = new LateTask(() =>
            {
                if (Player != null && Player.IsAlive() && killMode && GameStates.IsInTask) Player.SetKillCooldown(left);
            }, 0.3f, "Zeus.KillCooldown");
        }
    }

    // キルクールの残りを数える(会議の間は止まる。本編と同じ)
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || killCooldownLeft <= 0f || !Player.IsAlive()) return;
        if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
        killCooldownLeft -= Time.fixedDeltaTime;
    }

    // ───── 会議 ─────
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        // 会議の間は本人の画面をクルーに戻す(モードは覚えておき、会議の後に戻す)
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !killMode) return;
        SetKillerView(false);
        viewAfterMeeting = true;
    }

    public override void OnStartMeeting()
    {
        revealedText = "";
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        var first = !firstMeetingDone;
        firstMeetingDone = true;
        _ = new LateTask(() =>
        {
            if (!GameStates.IsMeeting || Player == null || !Player.IsAlive()) return;
            if (first)
            {
                firstRolesText = AllRolesText();
                Utils.SendMessageAutoSplit(firstRolesText, true, Title, Player.PlayerId);
            }
            var now = designated == null ? "まだ指定していません" : $"今の指定: {RoleName(designated.Value)}";
            Utils.SendMessageAutoSplit(
                $"△天罰: 「/cmd zeus 役職名」で天罰の役職を指定できます({now})。\n指定した役職でない人に天罰を下すと、自分が死にます。",
                true, Title, Player.PlayerId);
        }, 5f, "Zeus.Guide");
    }

    public override void AfterMeetingTasks()
    {
        // 会議の後はキルクールいっぱいから(本編と同じ)
        if (AmongUsClient.Instance.AmHost) killCooldownLeft = CalculateKillCooldown();
        if (!AmongUsClient.Instance.AmHost || !viewAfterMeeting) return;
        // 会議の後の処理は 2 回呼ばれる。暗転対策の役職の戻しが終わってから
        _ = new LateTask(() =>
        {
            if (!viewAfterMeeting || Player == null) return;
            if (!Player.IsAlive()) { viewAfterMeeting = false; return; }
            if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
            viewAfterMeeting = false;
            if (killMode) SetKillerView(true);
        }, 1.5f, "Zeus.AfterMeeting");
    }

    /// <summary>/zeus 役職名(会議中・生きているゼウスだけ)・/zeus 一覧(最初に分かった役職の一覧を見直す。いつでも)</summary>
    public static void Command(PlayerControl player, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (player.GetRoleClass() is not Zeus zeus)
        {
            Utils.SendMessageAutoSplit("/zeus はゼウスだけが使えます。", true, Title, player.PlayerId);
            return;
        }
        // 一覧: 最初の会議で知らせた役職の一覧をもう一度出す(流れて見逃した時用。ヘルプには載せず、役職の説明にだけ書いている)
        if (args.Length == 2 && args[1].Trim().ToLowerInvariant() is "一覧" or "いちらん" or "list" or "all")
        {
            Utils.SendMessageAutoSplit(zeus.firstRolesText ?? "この試合にいる役職は、最初の会議の始めに分かります。", true, Title, player.PlayerId);
            return;
        }
        if (!player.IsAlive() || !GameStates.IsMeeting)
        {
            Utils.SendMessageAutoSplit("天罰の指定は、生きている間の会議中だけできます。", true, Title, player.PlayerId);
            return;
        }
        var name = string.Join(" ", args.Skip(1)).Trim();
        if (name == "")
        {
            Utils.SendMessageAutoSplit("使い方: /cmd zeus 役職名", true, Title, player.PlayerId);
            return;
        }
        var role = ChatCommands.FindRoleByName(name);
        if (role == null || role.Value.IsAddOn() || role.Value is CustomRoles.GM)
        {
            Utils.SendMessageAutoSplit(ChatCommands.RoleNotFoundText(name, false), true, Title, player.PlayerId);
            return;
        }
        zeus.designated = role.Value;
        Logger.Info($"{player.GetNameWithRole()} : 天罰の役職を {role.Value} に指定", nameof(Zeus));
        Utils.SendMessageAutoSplit($"天罰の役職を {RoleName(role.Value)} にしました。", true, Title, player.PlayerId);
    }

    // ───── 全知全能 ─────
    private static string RoleName(CustomRoles role) => Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role));

    /// <summary>この試合にいる役職の一覧(陣営ごと。誰かは分からない)</summary>
    private string AllRolesText()
    {
        var roles = Main.AllPlayerControls
            .Where(pc => pc != null && pc.PlayerId != Player.PlayerId && !pc.Is(CustomRoles.GM))
            .Select(pc => pc.GetCustomRole())
            .ToList();
        var sb = new StringBuilder("★全知全能: この試合にいる役職");
        foreach (var (type, label) in new[]
        {
            (CustomRoleTypes.Impostor, "インポスター"), (CustomRoleTypes.Madmate, "マッドメイト"),
            (CustomRoleTypes.Crewmate, "クルー"), (CustomRoleTypes.Neutral, "第三陣営"),
        })
        {
            var group = roles.Where(r => r.GetCustomRoleTypes() == type)
                .GroupBy(r => r).OrderBy(g => g.Key.ToString())
                .Select(g => g.Count() > 1 ? $"{RoleName(g.Key)}×{g.Count()}" : RoleName(g.Key))
                .ToList();
            if (group.Count == 0) continue;
            sb.Append($"\n<size=90%>■ {label}</size>\n").Append(string.Join(" ・ ", group));
        }
        return sb.ToString();
    }

    public override bool OnCompleteTask()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return true;
        var need = OptionRevealTasks.GetInt();
        if (need > 0 && revealsLeft > 0)
        {
            tasksSinceReveal++;
            if (tasksSinceReveal >= need)
            {
                tasksSinceReveal = 0;
                revealsLeft--;
                Reveal();
            }
        }
        // タスクを全部終えたら配り直す
        if (MyTaskState.IsTaskFinished)
        {
            var before = MyTaskState.AllTasksCount;
            Player.Data.RpcSetTasks(System.Array.Empty<byte>());
            MyTaskState.AllTasksCount = before + Player.Data.Tasks.Count;
            Player.SyncSettings();
            Logger.Info($"{Player.GetNameWithRole()} : タスクを配り直した ({MyTaskState.CompletedTasksCount}/{MyTaskState.AllTasksCount})", nameof(Zeus));
        }
        return true;
    }

    /// <summary>生きている(設定で死んだ人も)役職を設定数だけ知る</summary>
    private void Reveal()
    {
        var count = OptionRevealCount.GetInt();
        if (count <= 0) return;
        var pool = Main.AllPlayerControls
            .Where(pc => pc != null && pc.PlayerId != Player.PlayerId && !pc.Is(CustomRoles.GM)
                && (pc.IsAlive() || OptionRevealIncludeDead.GetBool()))
            .Select(pc => pc.GetCustomRole())
            .Distinct()
            .OrderBy(_ => IRandom.Instance.Next(int.MaxValue))
            .Take(count)
            .ToList();
        if (pool.Count == 0) return;
        revealedText = string.Join(" ・ ", pool.Select(RoleName));
        Logger.Info($"{Player.GetNameWithRole()} : 全知全能 {string.Join(",", pool)} (残り {revealsLeft} 回)", nameof(Zeus));
        Utils.SendMessageAutoSplit($"★全知全能: {(OptionRevealIncludeDead.GetBool() ? "" : "生きている")}役職 {revealedText}\n(残り {revealsLeft} 回)", true, Title, Player.PlayerId);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── サボタージュを直せるか ─────
    private bool CanRepair => OptionCanFixSabotage.GetBool();
    bool ISystemTypeUpdateHook.UpdateReactorSystem(ReactorSystemType reactorSystem, byte amount) => CanRepair;
    bool ISystemTypeUpdateHook.UpdateHeliSabotageSystem(HeliSabotageSystem heliSabotageSystem, byte amount) => CanRepair;
    bool ISystemTypeUpdateHook.UpdateLifeSuppSystem(LifeSuppSystemType lifeSuppSystem, byte amount) => CanRepair;
    bool ISystemTypeUpdateHook.UpdateHudOverrideSystem(HudOverrideSystemType hudOverrideSystem, byte amount) => CanRepair;
    bool ISystemTypeUpdateHook.UpdateHqHudSystem(HqHudSystemType hqHudSystemType, byte amount) => CanRepair;
    bool ISystemTypeUpdateHook.UpdateSwitchSystem(SwitchSystem switchSystem, byte amount) => CanRepair;

    // ───── 表示 ─────
    /// <summary>死んだ人の陣営が分かる(名前の横に陣営の印)</summary>
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seer != Player || seen == null || seen == seer || seen.IsAlive()) return "";
        return Utils.GetTeamMark(seen.GetCustomRole(), 100, false);
    }

    public override string GetProgressText(bool comms = false)
    {
        var mode = killMode ? Utils.ColorString(Palette.ImpostorRed, "天") : Utils.ColorString(Palette.CrewmateBlue, "タ");
        var killColor = kills >= RequiredKills ? Color.green : Color.white;
        return $"({mode}){Utils.ColorString(killColor, $"[{kills}/{RequiredKills}]")}";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || !Player.IsAlive()) return "";
        var target = designated == null ? "未指定" : RoleName(designated.Value);
        var text = $"天罰: {target}";
        if (!isForMeeting && revealedText != "") text += $"\n全知全能: {revealedText}";
        return Utils.ColorString(RoleInfo.RoleColor, text);
    }

    // ───── 勝利 ─────
    /// <summary>
    /// 勝てるゼウスがいるか: 設定数のキルをしていて、自分たち以外にキルできる人が生きていない
    /// </summary>
    public static List<byte> WinnableZeusIds()
    {
        var alive = Main.AllAlivePlayerControls.Where(pc => !pc.Is(CountTypes.OutOfGame)).ToList();
        // 白狐のキルボタンは満腹ゲージなのでキル役ではない
        if (alive.Any(pc => !pc.Is(CustomRoles.Zeus) && pc.CanUseKillButton() && !pc.Is(CustomRoles.KitsuneSpirit)))
            return new();
        return alive.Where(pc => pc.GetRoleClass() is Zeus z && z.kills >= z.RequiredKills)
            .Select(pc => pc.PlayerId).ToList();
    }

    /// <summary>人数の判定で呼ぶ。勝てるゼウスがいれば単独勝利にする</summary>
    public static bool CheckWinByLivingPlayers()
    {
        var ids = WinnableZeusIds();
        if (ids.Count == 0) return false;
        CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Zeus);
        foreach (var id in ids) CustomWinnerHolder.WinnerIds.Add(id);
        Logger.Info($"ゼウスの単独勝利: {string.Join(",", ids)}", nameof(Zeus));
        return true;
    }

    /// <summary>ほかの勝利でゲームが終わる時に呼ぶ。勝てるゼウスがいれば、勝利優先度を比べて置き換える</summary>
    public static bool CheckWinOnGameEnd(CustomWinner currentWinner)
    {
        if (currentWinner is CustomWinner.Zeus or CustomWinner.Draw or CustomWinner.None) return false;
        if (OptionWinPriority == null) return false;
        var ids = WinnableZeusIds();
        if (ids.Count == 0) return false;
        if (!CustomWinnerHolder.SetPriorityWinner(CustomWinner.Zeus, OptionWinPriority.GetInt(), ids)) return false;
        Logger.Info($"{currentWinner} の勝利の時に勝てるゼウスがいたので、優先度 {OptionWinPriority.GetInt()} で上書き", nameof(Zeus));
        return true;
    }
}
