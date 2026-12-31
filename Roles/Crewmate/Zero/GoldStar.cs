using System.Collections.Generic;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// ゴールドスター / Gold Star (TOH_Zero・ネタ役)「さぁ、キミも輝くんだ！」
/// ・ペットを撫でると「タスクモード」と「スター付与モード」を切り替える(サンタと同じ仕組み)
///   スター付与モードの間だけ、本人の画面でインポスターになってキルボタンが出る(ほかの人の画面ではクルーのまま)
/// ・スター付与モードでキルボタンを押すと、相手がクルー陣営なら、相手に全員から見える ☆ が付く(殺さない)
///   相手がクルー陣営でなければ(インポスター・マッドメイト・第三陣営)、ゴールドスターが自殺する
/// ・付与は設定回数まで。1 回付与するごとに、設定数のタスクを終えている必要がある
/// </summary>
public sealed class GoldStar : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(GoldStar),
            player => new GoldStar(player),
            CustomRoles.GoldStar,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3600,
            SetupOptionItem,
            "ゴールドスター",
            "#ffd23f"
        );
    public GoldStar(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        used = 0;
        starMode = false;
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
    }

    private static OptionItem OptionCooldown;
    private static OptionItem OptionLimit;
    private static OptionItem OptionTasksPerStar;
    enum OptionName
    {
        GoldStarCooldown,
        GoldStarLimit,
        GoldStarTasksPerStar,
    }

    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.GoldStarCooldown, new(0.5f, 100f, 0.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionLimit = IntegerOptionItem.Create(RoleInfo, 11, OptionName.GoldStarLimit, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionTasksPerStar = IntegerOptionItem.Create(RoleInfo, 12, OptionName.GoldStarTasksPerStar, new(1, 10, 1), 2, false)
            .SetValueFormat(OptionFormat.Pieces);
    }

    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【ゴールドスター】");
    private static readonly string StarMark = Utils.ColorString(RoleInfo.RoleColor, "☆");

    /// <summary>☆ が付いた人(試合中ずっと・全員の画面)</summary>
    private static readonly HashSet<byte> starred = new();
    [GameModuleInitializer]
    public static void Init() => starred.Clear();

    private int used;
    /// <summary>スター付与モードか(false = タスクモード)</summary>
    private bool starMode;
    /// <summary>会議の前にスター付与モードだった(会議の後に戻す)</summary>
    private bool restoreAfterMeeting;

    /// <summary>今付与できる回数(回数の上限と、終えたタスクの数の両方で決まる)</summary>
    private int Available
    {
        get
        {
            var byTasks = MyTaskState.CompletedTasksCount / Mathf.Max(1, OptionTasksPerStar.GetInt());
            return Mathf.Max(0, Mathf.Min(OptionLimit.GetInt(), byTasks) - used);
        }
    }

    // ───── 付与(キルボタン) ─────
    public bool IsKiller => starMode;
    public bool CanUseKillButton() => Player.IsAlive() && starMode && Available > 0;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => OptionCooldown.GetFloat();
    public bool OverrideKillButtonText(out string text)
    {
        text = "スター";
        return true;
    }
    // スター付与モードで本人の画面がインポスターになっても、視界はクルーのまま
    public override void ApplyGameOptions(IGameOptions opt) => opt.SetVision(false);

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        info.DoKill = false; // スターを付けるだけなので殺さない(自殺より先に止める)
        var target = info.AttemptTarget;
        if (!AmongUsClient.Instance.AmHost || target == null || !starMode || Available <= 0) return;

        if (target.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Crewmate)
        {
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} はクルー陣営ではないので自殺", nameof(GoldStar));
            used++;
            MyState.DeathReason = CustomDeathReason.Suicide;
            Player.RpcMurderPlayer(Player);
            return;
        }
        if (starred.Contains(target.PlayerId))
        {
            // もう輝いている人には付けない(回数も使わない)
            Utils.SendMessageAutoSplit($"{target.GetRealName(true)} はもう輝いている。", true, Title, Player.PlayerId);
            Player.SetKillCooldown();
            return;
        }

        used++;
        starred.Add(target.PlayerId);
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} にスター (残り{Available})", nameof(GoldStar));
        Utils.SendMessageAutoSplit("ゴールドスターからスターをもらった！キミも輝いている！", true, Title, target.PlayerId);
        if (Available <= 0) SetStarMode(false);
        else Player.SetKillCooldown();
        Utils.NotifyRoles();
    }

    // ☆ が付いた人(全員の画面・会議中も)
    private static string GetMarkOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        return seen != null && starred.Contains(seen.PlayerId) ? StarMark : "";
    }

    // ───── ペット: モードの切り替え ─────
    public override bool UsePetAbility => Player.IsAlive() && used < OptionLimit.GetInt();
    public override float PetCooldown => 1f;
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !GameStates.IsInTask) return;
        if (!starMode && Available <= 0)
        {
            var need = (used + 1) * OptionTasksPerStar.GetInt() - MyTaskState.CompletedTasksCount;
            Utils.SendMessageAutoSplit($"タスクをあと{Mathf.Max(1, need)}個終わらせると、スター付与モードにできます。", true, Title, Player.PlayerId);
            return;
        }
        SetStarMode(!starMode);
    }

    private void SetStarMode(bool on)
    {
        if (!AmongUsClient.Instance.AmHost || starMode == on) return;
        if (on && (Available <= 0 || !Player.IsAlive())) return;
        starMode = on;
        // ホストのキルボタンは MOD が出すので、役職は変えない(サンタと同じ。ホストの役職は全員に送られる)
        var clientId = Player.GetClientId();
        if (clientId != -1 && !Player.AmOwner)
        {
            if (on)
            {
                // 本人の画面でだけインポスターにする。本物のインポスター側は本人の画面でクルーに見せる
                foreach (var target in Main.AllAlivePlayerControls)
                {
                    if (target.PlayerId == Player.PlayerId) continue;
                    if (target.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true) continue;
                    if (target.GetCustomRole().GetRoleTypes() is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper)
                        target.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
                }
                Player.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
            }
            else
            {
                // 死んでいたら幽霊のクルー(生きたクルーを送ると本人の画面で生き返る。サンタと同じ)
                Player.RpcSetRoleDesync(Player.IsAlive() ? RoleTypes.Crewmate : RoleTypes.CrewmateGhost, clientId);
            }
        }
        Logger.Info($"{Player.GetNameWithRole()} : {(on ? "スター付与モード" : "タスクモード")}", nameof(GoldStar));
        Player.MarkDirtySettings();
        if (on)
            _ = new LateTask(() =>
            {
                if (starMode && Player != null && Player.IsAlive() && GameStates.IsInTask) Player.SetKillCooldown();
            }, 0.3f, "GoldStar.Cooldown");
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // スター付与モードのまま死んだら(自殺も)、すぐタスクモードに戻して幽霊のクルーにする
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost || !starMode) return;
        _ = new LateTask(() =>
        {
            if (Player != null && !Player.IsAlive()) SetStarMode(false);
        }, 0.5f, "GoldStar.DeadReset");
    }

    // 会議の間はタスクモードにしておき、会議の後に戻す(サンタと同じ。通報の時点で戻す)
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        restoreAfterMeeting = starMode;
        SetStarMode(false);
    }
    public override void OnStartMeeting()
    {
        if (starMode) restoreAfterMeeting = true;
        SetStarMode(false);
    }
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !restoreAfterMeeting) return;
        // 会議の後の処理は 2 回呼ばれる。暗転対策の役職の戻しが終わってから戻す
        _ = new LateTask(() =>
        {
            if (!restoreAfterMeeting || Player == null || !Player.IsAlive()) return;
            if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
            restoreAfterMeeting = false;
            SetStarMode(true);
        }, 1.5f, "GoldStar.RestoreMode");
    }

    /// <summary>スター付与モードのゴールドスターか(本人の画面でインポスターになっている)</summary>
    public static bool IsInStarMode(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is GoldStar gs && gs.starMode && pc.IsAlive();

    public override string GetProgressText(bool comms = false)
    {
        var mode = starMode ? Utils.ColorString(RoleInfo.RoleColor, "(ス)") : Utils.ColorString(Palette.CrewmateBlue, "(タ)");
        var left = OptionLimit.GetInt() - used;
        return mode + Utils.ColorString(Available > 0 ? RoleInfo.RoleColor : Color.gray, $"({Available}/{left})");
    }
}
