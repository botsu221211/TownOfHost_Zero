using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles.AddOns.Common;
using TownOfHostZero.Roles.AddOns.Impostor;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;
using TownOfHostZero.Roles.Madmate;
using TownOfHostZero.Roles.Neutral;

namespace TownOfHostZero.Roles.Impostor;

/// <summary>
/// タナトフォビア (TownOfHost_L のコードをもとに Zero に合わせたもの)。最初は自分をクルーメイトだと思っているインポスター。
/// ・ほかの人の近くにいた時間の合計が設定の秒数になると、いちばん近い人を勝手にキルする(その場から動かない)
/// ・設定の回数キルすると自覚して、普通のインポスターになる
/// ・自覚するまでは、本人・仲間のインポスター・マッドの誰にもインポスターだと分からない(IsHidden)
/// ・設定で、自覚した後も自動キルを続けられる
/// 勝敗の人数には、最初からインポスターとして数える。
/// </summary>
public sealed class Thanatophobia : RoleBase, IImpostor, IAwakeningRole
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Thanatophobia),
            player => new Thanatophobia(player),
            CustomRoles.Thanatophobia,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3900,
            SetupOptionItem,
            "タナトフォビア"
        );
    public Thanatophobia(PlayerControl player)
    : base(
        RoleInfo,
        player,
        // 自覚するまでは、クルーと同じようにタスクができる(タスク勝利には数えない)
        () => HasTask.ForRecompute
    )
    { }

    private static OptionItem OptionNearSeconds;
    private static OptionItem OptionRange;
    private static OptionItem OptionAwakenKills;
    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionCanVent;
    private static OptionItem OptionCanSabotage;
    private static OptionItem OptionKeepAutoKill;
    enum OptionName
    {
        ThanatophobiaNearSeconds,
        ThanatophobiaRange,
        ThanatophobiaAwakenKills,
        ThanatophobiaKillCooldown,
        ThanatophobiaCanVent,
        ThanatophobiaCanSabotage,
        ThanatophobiaKeepAutoKill,
    }

    private static void SetupOptionItem()
    {
        OptionNearSeconds = FloatOptionItem.Create(RoleInfo, 10, OptionName.ThanatophobiaNearSeconds, new(0f, 999f, 0.5f), 25f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRange = FloatOptionItem.Create(RoleInfo, 11, OptionName.ThanatophobiaRange, new(0.25f, 10f, 0.25f), 1.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionAwakenKills = IntegerOptionItem.Create(RoleInfo, 12, OptionName.ThanatophobiaAwakenKills, new(1, 15, 1), 2, false)
            .SetValueFormat(OptionFormat.Times);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 13, OptionName.ThanatophobiaKillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 14, OptionName.ThanatophobiaCanVent, true, false);
        OptionCanSabotage = BooleanOptionItem.Create(RoleInfo, 15, OptionName.ThanatophobiaCanSabotage, true, false);
        OptionKeepAutoKill = BooleanOptionItem.Create(RoleInfo, 16, OptionName.ThanatophobiaKeepAutoKill, false, false);
    }

    private static readonly string Title = Utils.ColorString(Palette.ImpostorRed, "【タナトフォビア】");
    [GameModuleInitializer]
    public static void Init()
    {
        autoKilling = null;
    }

    private bool awakened;
    private float nearSeconds;
    private int autoKills;
    /// <summary>暗転対策で、本人の画面でだけインポスターに見せている人</summary>
    private byte standInId = byte.MaxValue;
    /// <summary>会議の後、この時刻までは近くにいた時間を数えない(全員が同じ所から始まるため)</summary>
    private float countFrom;
    /// <summary>会議の後に数え始めるまでの秒数。客の追放画面が閉じ終わるのも待つ</summary>
    private const float AfterMeetingWait = 3f;

    /// <summary>自動キルの確認をしている最中のタナトフォビア</summary>
    private static Thanatophobia autoKilling;
    /// <summary>自覚するまで付けない名前の色(自動キルを止めた相手との間のもの)</summary>
    private readonly System.Collections.Generic.List<(byte seer, byte target, string color)> deferredColors = new();

    public bool IsAwakened => awakened;

    /******** ほかのコードから使う判定 ********/

    /// <summary>
    /// まだ自覚していないタナトフォビアか。自覚するまでは PlayerControl.Is(CustomRoleTypes) でもクルーとして扱う
    /// (役職を配っている途中でも正しく返す。試合が終わったら本当の陣営に戻る)
    /// </summary>
    public static bool IsHidden(PlayerControl pc)
        => pc != null && pc.GetCustomRole() == CustomRoles.Thanatophobia
            && pc.GetRoleClass() is not Thanatophobia { awakened: true }
            && !GameStates.IsLobby && CustomWinnerHolder.WinnerTeam == CustomWinner.Default;

    /// <summary>本人の画面での役職。自覚した後は、会議の後などに送り直す時もインポスターにする(ホストはキルボタンを MOD が出すので変えない)</summary>
    public static RoleTypes OwnViewRole(PlayerControl pc, RoleTypes baseRole)
        => pc.GetRoleClass() is Thanatophobia { awakened: true } && !pc.AmOwner ? RoleTypes.Impostor : baseRole;

    /// <summary>
    /// 自動キルがマッドガーディアン・シュレディンガーの猫などに止められた時、付くはずの名前の色を自覚するまで待たせるか。
    /// すぐ付けると、本人や相手に正体が分かってしまう (NameColorManager.Add から呼ぶ)
    /// </summary>
    public static bool DefersNameColor(byte seerId, byte targetId, string color)
    {
        if (autoKilling == null || (seerId != autoKilling.Player.PlayerId && targetId != autoKilling.Player.PlayerId)) return false;
        autoKilling.deferredColors.Add((seerId, targetId, color));
        return true;
    }

    /// <summary>
    /// 暗転対策 (AntiBlackout) で viewer の画面に見せるインポスターの一覧から、正体がばれる分を外す。
    /// ・自覚していない本人には、本人をインポスターにしない(ほかにいなければ、代わりの 1 人を見せる)
    /// ・仲間のインポスターには、自覚していないタナトフォビアを見せない(画面で名前が赤くなる)
    /// </summary>
    public static System.Collections.Generic.List<PlayerControl> FilterDummies(System.Collections.Generic.List<PlayerControl> list, PlayerControl viewer, int exiledId)
    {
        if (!list.Any(IsHidden) || !viewer.IsAlive()) return list;
        if (IsHidden(viewer))
        {
            var others = list.Where(pc => pc.PlayerId != viewer.PlayerId).ToList();
            if (others.Count == 0 && viewer.GetRoleClass() is Thanatophobia role && role.StandIn(exiledId) is { } standIn) others.Add(standIn);
            return others;
        }
        return viewer.Is(CustomRoleTypes.Impostor) && viewer.PlayerId != exiledId
            ? list.Where(pc => !IsHidden(pc)).ToList()
            : list;
    }

    private PlayerControl StandIn(int exiledId)
    {
        bool Usable(PlayerControl pc) => pc != null && pc.IsAlive() && pc.PlayerId != Player.PlayerId && pc.PlayerId != exiledId;
        var current = Utils.GetPlayerById(standInId);
        if (!Usable(current)) current = Main.AllAlivePlayerControls.FirstOrDefault(Usable);
        standInId = current?.PlayerId ?? byte.MaxValue;
        return current;
    }

    /******** 自覚した後の能力 ********/

    public bool CanKill => awakened;
    public bool CanUseKillButton() => awakened && Player.IsAlive();
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseImpostorVentButton() => awakened && OptionCanVent.GetBool();
    public bool CanUseSabotageButton() => awakened && OptionCanSabotage.GetBool();

    public override void ApplyGameOptions(IGameOptions opt)
    {
        if (awakened) opt.SetVision(true);
    }

    /******** 近くにいる人を勝手にキルする(自覚する前。設定で自覚した後も) ********/

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || (awakened && !OptionKeepAutoKill.GetBool()) || !Main.introDestroyed || !Player.IsAlive()) return;
        if (MeetingHud.Instance != null || ExileController.Instance != null) return;
        if (Time.time < countFrom || !CanTouch(Player)) return;

        var position = Player.GetTruePosition();
        var range = OptionRange.GetFloat();
        PlayerControl nearest = null;
        foreach (var pc in Main.AllAlivePlayerControls)
        {
            if (pc.PlayerId == Player.PlayerId || !CanTouch(pc)) continue;
            var distance = Vector2.Distance(position, pc.GetTruePosition());
            if (distance > range) continue;
            range = distance;
            nearest = pc;
        }
        if (nearest == null) return;

        nearSeconds += Time.fixedDeltaTime;
        if (nearSeconds < OptionNearSeconds.GetFloat()) return;
        nearSeconds = 0f;
        if (!AutoKill(nearest)) return;
        if (awakened) return;
        autoKills++;
        Logger.Info($"{Player.GetNameWithRole()} の自動キル {autoKills}/{OptionAwakenKills.GetInt()} 回目", nameof(Thanatophobia));
        if (autoKills >= OptionAwakenKills.GetInt()) Awaken();
    }

    /// <summary>距離を測る人か(ベントの中・はしご・エアシップで湧く場所を選んでいる間などは数えない)</summary>
    private static bool CanTouch(PlayerControl pc)
        => pc != null && !CustomNetObject.Is(pc) && !pc.Is(CustomRoles.GM)
            && !pc.inVent && !pc.onLadder && !pc.inMovingPlat
            && Vector2.Distance(pc.GetTruePosition(), new Vector2(-25f, 40f)) > 3f;

    /// <summary>
    /// 相手が自分で倒れる形のキル(キルした人が相手の所へ移らない。ブーメランと同じ)。
    /// 仲間のインポスターも倒す。仲間だけ倒れないと、一緒にいるだけでタナトフォビアだと分かってしまうため
    /// </summary>
    private bool AutoKill(PlayerControl target)
    {
        var info = new MurderInfo(Player, target, Player, target);
        bool passed;
        if (!awakened) autoKilling = this; // 自覚した後は隠さなくてよい
        try { passed = CustomRoleManager.RunGuards(info, target.GetRoleClass()); }
        finally { autoKilling = null; }
        if (!passed || !info.CanKill || !info.DoKill)
        {
            Logger.Info($"{Player.GetNameWithRole()} の自動キルが {target.GetNameWithRole()} のガードに止められた", nameof(Thanatophobia));
            return false;
        }
        PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Kill;
        target.SetRealKiller(Player);
        CustomRoleManager.CheckMurderInfos[target.PlayerId] = new MurderInfo(Player, target, target, target);
        target.RpcMurderPlayer(target);
        return true;
    }

    /******** 自覚 ********/

    private void Awaken()
    {
        // 自分が先に倒れた時(ラバーズの後追いなど)・そのキルで試合が終わった時は自覚しない
        if (awakened || !Player.IsAlive() || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        awakened = true;
        Logger.Info($"{Player.GetNameWithRole()} : 自覚", nameof(Thanatophobia));

        SendImpostorView();
        RevealToAllies();
        LastImpostor.SetSubRole();

        Player.ResetKillCooldown();
        Player.MarkDirtySettings();
        _ = new LateTask(() =>
        {
            if (Player == null || !Player.IsAlive() || !GameStates.IsInTask) return;
            Player.SetKillCooldown();
            Player.KillFlash();
            if (Player.AmOwner) HudManager.Instance.SetHudActive(true); // ホストの画面にサボタージュのボタンを出す
        }, 0.3f, "Thanatophobia.KillCooldown");

        Utils.SendMessageAutoSplit("思い出した…！ あなたは「タナトフォビア」です。\nこれからはインポスターとしてキルできます。\n仲間のインポスターは名前が赤く見えます。",
            true, Title, Player.PlayerId);
        Utils.NotifyRoles();
    }

    /// <summary>会議の後は、全員のデータの送り直しでホストの画面の役職(クルー)に戻ることがあるので、見え方を送り直す</summary>
    public override void AfterMeetingTasks()
    {
        countFrom = Time.time + AfterMeetingWait;
        ResendImpostorView(1.5f);
    }
    /// <summary>生き返った後に呼ぶ (Modules.Revive)。仲間の画面ではクルーで生き返るので、見え方を送り直す</summary>
    public void OnRevived() => ResendImpostorView(2.5f);
    private void ResendImpostorView(float delay)
    {
        if (!AmongUsClient.Instance.AmHost || !awakened) return;
        _ = new LateTask(() =>
        {
            if (Player == null || !Player.IsAlive() || !GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
            SendImpostorView();
        }, delay, "Thanatophobia.ResendView");
    }

    /// <summary>本人の画面をインポスターにして、本物のインポスターとお互いを仲間に見せる</summary>
    private void SendImpostorView()
    {
        var clientId = Player.GetClientId();
        var standIn = Utils.GetPlayerById(standInId);
        standInId = byte.MaxValue;
        foreach (var pc in Main.AllAlivePlayerControls)
        {
            if (pc.PlayerId == Player.PlayerId || !pc.Is(CountTypes.Impostor)) continue;
            // 自覚していない別のタナトフォビアと、エゴイストなど自分の画面でだけインポスターの人は、仲間に見せない
            var ally = pc.Is(CustomRoleTypes.Impostor) && pc.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor != true;
            if (clientId != -1 && !Player.AmOwner) pc.RpcSetRoleDesync(ally ? RoleTypes.Impostor : RoleTypes.Crewmate, clientId);
            if (ally && !pc.AmOwner && pc.GetClientId() != -1) Player.RpcSetRoleDesync(RoleTypes.Impostor, pc.GetClientId());
        }
        if (clientId == -1 || Player.AmOwner) return;
        if (standIn != null && standIn.IsAlive() && !standIn.Is(CountTypes.Impostor)) standIn.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
        Player.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
    }

    /// <summary>インポスターが分かる役職に、隠していた分を見せる</summary>
    private void RevealToAllies()
    {
        foreach (var (seer, target, color) in deferredColors) NameColorManager.Add(seer, target, color);
        deferredColors.Clear();
        foreach (var role in CustomRoleManager.AllActiveRoles.Values.ToArray())
        {
            MatchErrors.RunRole(role, "タナトフォビアの自覚", () =>
            {
                switch (role)
                {
                    case Egoist egoist: NameColorManager.Add(Player.PlayerId, egoist.Player.PlayerId); break;
                    case EvilTracker tracker: tracker.AddImpostor(Player.PlayerId); break;
                    case SchrodingerCat cat: cat.CheckAndAddNameColorToImpostors(); break;
                    case MadSnitch snitch: snitch.CheckAndAddNameColorToImpostors(); break;
                    case MadConnecter mad when mad.KnowsImpostor(): NameColorManager.Add(mad.Player.PlayerId, Player.PlayerId, Player.GetRoleColorCode()); break;
                }
            });
        }
        foreach (var pc in Main.AllPlayerControls)
            if (Loyalty.IsThisRole(pc.PlayerId)) NameColorManager.Add(pc.PlayerId, Player.PlayerId);
    }
}
