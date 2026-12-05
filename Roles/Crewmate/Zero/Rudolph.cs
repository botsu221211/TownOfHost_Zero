using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Crewmate;

/// <summary>
/// ルドルフ / Rudolph (TOH_Zero・クリスマス役職。12月は普通の役職、1月からはネタ役)
/// 「真っ赤な鼻でサンタを先導する導きとなろう」
/// ・ベントに入ると「タスクモード」と「任命モード」を切り替える(ベントからはすぐ出される)
///   任命モードの間だけ、本人の画面でインポスターになってキルボタンが出る(ほかの人の画面ではクルーのまま)
/// ・任命モードでキルボタンを押すと、相手をサンタに任命する(1回だけ)。任命されたサンタはタスクが無い
///   ただし相手がインポスター陣営なら、ルドルフが自殺する
/// ・任命した後はモードを切り替えられない(タスクモードのまま。ベントは普通に使える)
/// ・任命した後にペットを撫でると、自分が任命したサンタを自分の所にテレポートさせる
/// ・自分の名前は、全員の画面で常に赤い(真っ赤なお鼻)
/// ・赤く光るお鼻で、停電の影響を受けない(ルドルフの個性)
/// </summary>
public sealed class Rudolph : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Rudolph),
            player => new Rudolph(player),
            CustomRoles.Rudolph,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 2700,
            SetupOptionItem,
            "ルドルフ",
            "#b5651d"
        );
    public Rudolph(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        appointMode = false;
        appointed = false;
        santaId = byte.MaxValue;
    }

    private static OptionItem OptionAppointCooldown;
    private static OptionItem OptionTeleportCooldown;
    enum OptionName
    {
        RudolphAppointCooldown,
        RudolphTeleportCooldown,
    }

    private static void SetupOptionItem()
    {
        OptionAppointCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.RudolphAppointCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionTeleportCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.RudolphTeleportCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    /// <summary>名前の色(全員の画面で常にこの色)</summary>
    public const string NoseColor = "#ff1a1a";
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【ルドルフ】");

    /// <summary>任命モードか(false = タスクモード)</summary>
    private bool appointMode;
    /// <summary>もうサンタを任命した</summary>
    private bool appointed;
    /// <summary>任命したサンタ</summary>
    private byte santaId;
    private float lastToggleTime = -10f;
    /// <summary>会議の前に任命モードだった(会議の後に戻す)</summary>
    private bool restoreAfterMeeting;

    // ───── 任命(キルボタン) ─────
    public bool IsKiller => appointMode;
    public bool CanUseKillButton() => Player.IsAlive() && appointMode && !appointed;
    public bool CanUseSabotageButton() => false;
    // 任命モード(本人の画面でインポスター)の間は、インポスターのベントでタスクモードに戻す
    public bool CanUseImpostorVentButton() => Player.IsAlive() && appointMode;
    public float CalculateKillCooldown() => OptionAppointCooldown.GetFloat();
    public bool OverrideKillButtonText(out string text)
    {
        text = "任命";
        return true;
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        var crewVision = opt.GetFloat(FloatOptionNames.CrewLightMod);
        // 任命モードで本人の画面がインポスターになっても、視界はクルーのまま
        opt.SetVision(false);
        // 赤く光るお鼻: 停電の影響を受けない(任命モードでインポスターの視界を使う時も同じ)
        if (Utils.IsActive(SystemTypes.Electrical))
        {
            opt.SetFloat(FloatOptionNames.CrewLightMod, crewVision * 5);
            opt.SetFloat(FloatOptionNames.ImpostorLightMod, crewVision);
        }
        // 任命の前はモードの切り替えに使うので、ベントはすぐ使えるように
        if (!appointed)
        {
            AURoleOptions.EngineerCooldown = 0.1f;
            AURoleOptions.EngineerInVentMaxTime = 1f;
        }
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        info.DoKill = false; // 任命なので殺さない
        var target = info.AttemptTarget;
        if (!AmongUsClient.Instance.AmHost || target == null || !appointMode || appointed) return;

        // インポスター陣営を任命しようとすると自殺
        if (target.GetCustomRole().GetCustomRoleTypes() == CustomRoleTypes.Impostor)
        {
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} はインポスター陣営なので自殺", nameof(Rudolph));
            appointed = true;
            MyState.DeathReason = CustomDeathReason.Suicide;
            Player.RpcMurderPlayer(Player);
            return;
        }

        appointed = true;
        santaId = target.PlayerId;
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} をサンタに任命", nameof(Rudolph));
        SetAppointMode(false);
        Santa.GiveRole(target, CustomRoles.Santa);
        // 任命されたサンタはタスクが無い
        if (target.GetRoleClass() is Santa santa) santa.MarkAppointed();
        GameData.Instance.RecomputeTaskCounts();

        var santaName = Utils.ColorString(Utils.GetRoleColor(CustomRoles.Santa), Utils.GetRoleName(CustomRoles.Santa));
        Utils.SendMessageAutoSplit($"ルドルフに{santaName}に任命されました！\nペットでプレゼントモードにして、良い子にプレゼントを配ろう。(タスクはありません)", true, Title, target.PlayerId);
        Utils.SendMessageAutoSplit($"{target.GetRealName(true)} を{santaName}に任命しました。\nペットを撫でると、サンタを自分の所に呼べます。", true, Title, Player.PlayerId);
    }

    // ───── ベント: モードの切り替え(任命の前だけ) ─────
    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        if (appointed || !Player.IsAlive()) return true; // 任命の後は普通のベント
        if (!AmongUsClient.Instance.AmHost) return false;
        // ホストのベントは 2 回呼ばれることがあるので、1 秒以内の連続は無視する
        if (Time.time - lastToggleTime < 1f) return false;
        lastToggleTime = Time.time;
        _ = new LateTask(() =>
        {
            if (Player != null && Player.IsAlive() && GameStates.IsInTask) SetAppointMode(!appointMode);
        }, 0.6f, "Rudolph.ToggleMode");
        return false; // すぐ出す
    }

    private void SetAppointMode(bool on)
    {
        if (!AmongUsClient.Instance.AmHost || appointMode == on) return;
        if (on && (appointed || !Player.IsAlive())) return;
        appointMode = on;
        // ホストのキルボタンは MOD が出すので、役職は変えない(サンタと同じ)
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
                // 死んでいたら幽霊のクルー(サンタと同じ。生きたクルーを送ると本人の画面で生き返る)
                Player.RpcSetRoleDesync(Player.IsAlive() ? RoleTypes.Engineer : RoleTypes.CrewmateGhost, clientId);
            }
        }
        Logger.Info($"{Player.GetNameWithRole()} : {(on ? "任命モード" : "タスクモード")}", nameof(Rudolph));
        Player.MarkDirtySettings();
        if (on)
            _ = new LateTask(() =>
            {
                if (appointMode && Player != null && Player.IsAlive() && GameStates.IsInTask) Player.SetKillCooldown();
            }, 0.3f, "Rudolph.Cooldown");
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── ペット: 任命したサンタを呼ぶ ─────
    public override bool UsePetAbility => Player.IsAlive() && appointed && santaId != byte.MaxValue;
    public override float PetCooldown => OptionTeleportCooldown.GetFloat();
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        var santa = Utils.GetPlayerById(santaId);
        if (santa == null || !santa.IsAlive() || santa.inVent || santa.onLadder || santa.inMovingPlat)
        {
            Utils.SendMessageAutoSplit(santa == null || !santa.IsAlive() ? "サンタはもういない…" : "今はサンタを呼べない。", true, Title, Player.PlayerId);
            PetAbility.KeepCooldown = true;
            return;
        }
        santa.RpcSnapTo(Player.transform.position);
        Logger.Info($"{Player.GetNameWithRole()} : サンタ {santa.GetNameWithRole()} を呼んだ", nameof(Rudolph));
        Utils.SendMessageAutoSplit("ルドルフに呼ばれました！", true, Title, santa.PlayerId);
    }

    // 任命モードのまま死んだら(自殺も)、すぐタスクモードに戻して幽霊のクルーにする
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost || !appointMode) return;
        _ = new LateTask(() =>
        {
            if (Player != null && !Player.IsAlive()) SetAppointMode(false);
        }, 0.5f, "Rudolph.DeadReset");
    }

    // 会議の間はタスクモードにしておき、会議の後に戻す(サンタと同じ)
    public override void OnStartMeeting()
    {
        restoreAfterMeeting = appointMode;
        SetAppointMode(false);
    }
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !restoreAfterMeeting) return;
        _ = new LateTask(() =>
        {
            if (!restoreAfterMeeting || Player == null || !Player.IsAlive() || appointed) return;
            if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
            restoreAfterMeeting = false;
            SetAppointMode(true);
        }, 1.5f, "Rudolph.RestoreMode");
    }

    /// <summary>任命モードのルドルフか(本人の画面でインポスターになっている)</summary>
    public static bool IsAppointing(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Rudolph r && r.appointMode && pc.IsAlive();

    public override string GetProgressText(bool comms = false)
    {
        if (appointed) return Utils.ColorString(Color.gray, "(任命済)");
        return appointMode ? Utils.ColorString(new Color32(255, 26, 26, 255), "(任)") : Utils.ColorString(Palette.CrewmateBlue, "(タ)");
    }
}
