using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// シスター / Nun (TOH_Zero・クルー陣営)「祈る神がいるのなら…」
/// ・設定数のタスクを終えると、ペットで祈れるようになる(エンジニア。ベントも使える)
/// ・祈ると、生きている全員(自分も)が設定秒数動けなくなる
/// ・その間にキルしようとした人のキルは起きず、その人のキルクールが最初からになる(ガードを貫通するキルも止める)
/// ・動けない間は、シスターの名前の横に ★ が付く(全員の画面)
/// ・会議になると、その時点で解ける
/// 足の速さは書き換えず、送る設定の所(PlayerGameOptionsSender)で 0 にするので、ほかの役職の速さの変化とぶつからない
/// </summary>
public sealed class Nun : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Nun),
            player => new Nun(player),
            CustomRoles.Nun,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3400,
            SetupOptionItem,
            "シスター",
            "#b9a7ff"
        );
    public Nun(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
        CustomRoleManager.SuffixOthers.Add(GetSuffixOthers);
    }

    private static OptionItem OptionNeedTasks;
    private static OptionItem OptionCooldown;
    private static OptionItem OptionDuration;
    enum OptionName
    {
        NunNeedTasks,
        NunCooldown,
        NunDuration,
    }

    private static void SetupOptionItem()
    {
        OptionNeedTasks = IntegerOptionItem.Create(RoleInfo, 10, OptionName.NunNeedTasks, new(0, 10, 1), 3, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.NunCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionDuration = FloatOptionItem.Create(RoleInfo, 12, OptionName.NunDuration, new(0f, 180f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【シスター】");
    private static readonly string Star = Utils.ColorString(RoleInfo.RoleColor, "★");

    // ───── 祈り(全員の足止め) ─────
    /// <summary>足止めが終わる時刻(Time.time)。足止め中でなければ負</summary>
    private static float freezeUntil = -1f;
    /// <summary>今祈っているシスター</summary>
    private static byte prayingId = byte.MaxValue;
    /// <summary>祈りの光の絵 (全員に見える)</summary>
    private static CustomNetObject art;
    /// <summary>試合・足止めごとに増やす(遅れて走る解除が、新しい足止めを解かないように)</summary>
    private static int freezeVersion;

    [GameModuleInitializer]
    public static void Init()
    {
        freezeUntil = -1f;
        prayingId = byte.MaxValue;
        freezeVersion++;
    }

    private static bool Active => freezeUntil > 0f && Time.time < freezeUntil && GameStates.IsInTask;

    /// <summary>今動けない人か(PlayerGameOptionsSender から呼ぶ)</summary>
    public static bool IsFrozen(PlayerControl pc) => Active && pc != null && pc.IsAlive();

    /// <summary>
    /// 足止め中のキルを止める(CustomRoleManager.RunGuards の最初から呼ぶ)。止めたら true。
    /// キルした人のキルクールは最初からにする
    /// </summary>
    public static bool BlocksKill(MurderInfo info)
    {
        if (!Active || info == null || info.IsSuicide) return false;
        info.CanKill = false;
        try
        {
            var killer = info.AttemptKiller;
            Logger.Info($"{killer?.GetNameWithRole()} => {info.AttemptTarget?.GetNameWithRole()} : シスターの祈りの間なのでキルが起きない", nameof(Nun));
            if (killer != null && killer.IsAlive()) killer.SetKillCooldown();
        }
        catch (System.Exception ex) { Modules.MatchErrors.Report("シスターのキル止め", ex); }
        return true;
    }

    private bool TasksReady => MyTaskState.HasCompletedEnoughCountOfTasks(OptionNeedTasks.GetInt());

    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => OptionCooldown.GetFloat();
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !GameStates.IsInTask) { PetAbility.KeepCooldown = true; return; }
        if (!TasksReady)
        {
            PetAbility.KeepCooldown = true;
            Utils.SendMessageAutoSplit($"タスクをあと{OptionNeedTasks.GetInt() - MyTaskState.CompletedTasksCount}個終わらせると、祈れるようになります。", true, Title, Player.PlayerId);
            return;
        }
        if (Active)
        {
            PetAbility.KeepCooldown = true; // ほかのシスターが祈っている間は重ねない
            return;
        }
        var duration = OptionDuration.GetFloat();
        if (duration <= 0f) return;

        freezeUntil = Time.time + duration;
        prayingId = Player.PlayerId;
        var version = ++freezeVersion;
        art = Modules.SkillArt.Play("シスター", Player.GetTruePosition(), duration, Modules.SkillArt.Prayer);
        Logger.Info($"{Player.GetNameWithRole()} : 祈り ({duration}秒、全員の足止め)", nameof(Nun));
        Utils.MarkEveryoneDirtySettings();
        Utils.NotifyRoles();
        _ = new LateTask(() => EndFreeze(version, "時間切れ"), duration, "Nun.EndFreeze");
    }

    private static void EndFreeze(int version, string why)
    {
        if (version != freezeVersion || freezeUntil < 0f) return;
        freezeUntil = -1f;
        prayingId = byte.MaxValue;
        art?.Despawn();
        art = null;
        Logger.Info($"祈りが終わった ({why})", nameof(Nun));
        if (!GameStates.IsInGame) return;
        Utils.MarkEveryoneDirtySettings();
        Utils.NotifyRoles();
    }

    // 会議になったら、その時点で解く(会議の後に動けないままにならないように)
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => EndFreeze(freezeVersion, "会議");
    public override void OnStartMeeting() => EndFreeze(freezeVersion, "会議");

    // 祈っている間は、シスターの名前の横に ★(全員の画面)
    private static string GetMarkOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        return !isForMeeting && Active && seen != null && seen.PlayerId == prayingId ? Star : "";
    }

    // 動けない人には、バグではなく祈りのせいだと分かるように出す
    private static string GetSuffixOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        return !isForMeeting && seer == seen && IsFrozen(seer) ? Utils.ColorString(RoleInfo.RoleColor, "† 祈りの時間 † 動けません") : "";
    }

    public override string GetProgressText(bool comms = false)
        => TasksReady ? Utils.ColorString(RoleInfo.RoleColor, "(祈)") : "";
}
