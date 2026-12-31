using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// 九尾の狐 / Nine-Tailed Fox (TOH_Zero)
/// ・キルボタンで相手に妖術をかける(同時にかけられるのは 1 人だけ。かけ直すと前の相手の妖術は消える)
/// ・ファントムボタンで、妖術をかけた相手を遠くから焼き殺す
/// ・妖術で焼き殺した場所には、設定ターンの間「焼き跡」が残る
/// ・盤面が自分と、キルできない人の 2 人(または自分だけ)になったら単独勝利
/// ・判定は「九尾の狐」。生きている間は、インポスターが全滅しても人数による勝敗はつかない
/// </summary>
public sealed class NineTailedFox : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(NineTailedFox),
            player => new NineTailedFox(player),
            CustomRoles.NineTailedFox,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 1600,
            SetupOptionItem,
            "九尾の狐",
            "#FFB347",
            isDesyncImpostor: true,
            countType: CountTypes.NineTailedFox,
            assignInfo: new RoleAssignInfo(CustomRoles.NineTailedFox, CustomRoleTypes.Neutral)
            {
                AssignCountRule = new(1, 1, 1)
            }
        );
    public NineTailedFox(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        cursedId = byte.MaxValue;
    }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionAbilityCooldown;
    private static OptionItem OptionCanVent;
    private static OptionItem OptionBurnTurns;
    enum OptionName
    {
        NineTailedFoxAbilityCooldown,
        NineTailedFoxCanVent,
        NineTailedFoxBurnTurns,
    }

    /// <summary>妖術をかけている相手(いなければ byte.MaxValue)</summary>
    private byte cursedId;

    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 1f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionAbilityCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.NineTailedFoxAbilityCooldown, new(0f, 255f, 1f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 12, OptionName.NineTailedFoxCanVent, true, false);
        OptionBurnTurns = IntegerOptionItem.Create(RoleInfo, 13, OptionName.NineTailedFoxBurnTurns, new(1, 5, 1), 2, false)
            .SetValueFormat(OptionFormat.Turns);
    }

    // ===== キルボタン = 妖術をかける =====
    /// <summary>焼き殺している最中だけ true(ガード・役職のキル防止などを効かせる)</summary>
    private bool burning;
    /// <summary>
    /// 妖術をかけるだけの時はキルではないので、相手のガードを消費したり、相手の「キルされそうになった時」の能力を
    /// 動かしたりしない。焼き殺す時だけキル役として扱う
    /// </summary>
    public bool IsKiller => burning;
    public bool CanUseKillButton() => Player.IsAlive();
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool OverrideKillButtonText(out string text)
    {
        text = "妖術";
        return true;
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        // キルはせずに妖術をかける(前の相手の妖術は消える)
        info.DoKill = false;
        var target = info.AttemptTarget;
        if (target == null || !target.IsAlive()) return;
        cursedId = target.PlayerId;
        Logger.Info($"{Player.GetNameWithRole()} が {target.GetNameWithRole()} に妖術をかけた", nameof(NineTailedFox));
        Player.SetKillCooldown();
        // キルが取り消された知らせの後にもう一度キルクールを合わせる(取り消しで 0 に戻ることがある)
        _ = new LateTask(() =>
        {
            if (Player != null && Player.IsAlive() && GameStates.IsInTask) Player.SetKillCooldown();
        }, 0.5f, "NineTailedFox.CurseCooldown");
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = OptionAbilityCooldown.GetFloat();
    }

    // ===== ファントムボタン = 妖術をかけた相手を焼き殺す =====
    public override string GetAbilityButtonText() => "焼殺";

    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        // 透明にはならない。キルクールは変えない
        killCooldown = -1f;
        canResetAbilityCooldown = false;
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !GameStates.IsInTask) return false;

        var target = cursedId == byte.MaxValue ? null : Utils.GetPlayerById(cursedId);
        if (target == null || !target.IsAlive() || target.Data == null || target.Data.Disconnected)
        {
            cursedId = byte.MaxValue;
            Utils.NotifyRoles(SpecifySeer: Player);
            return false;
        }

        // ベントの中・昇降機・はしごの途中の相手は今は焼けない(妖術もクールダウンもそのまま)
        // (ホストの画面の inVent は追い出した後も残ることがあるので、ベントの管理を見る)
        if (VentBooter.IsInVent(target) || target.inMovingPlat || target.onLadder
            || target.MyPhysics.Animations.IsPlayingAnyLadderAnimation())
        {
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} は今は焼けない状態", nameof(NineTailedFox));
            return false;
        }

        // 先に相手を炎で包む (全員の画面)。少し後に焼き殺す
        cursedId = byte.MaxValue;
        canResetAbilityCooldown = true;
        Burning.Add(target.PlayerId);
        Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: target);
        _ = new LateTask(() =>
        {
            Burning.Remove(target.PlayerId);
            try { BurnNow(target); }
            catch (System.Exception ex) { Logger.Exception(ex, nameof(NineTailedFox)); }
            if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: target);
        }, BurnDelay, "NineTailedFox.Burn");
        return false;
    }

    /// <summary>炎に包まれている人 (名前を炎の絵にする)</summary>
    private static readonly HashSet<byte> Burning = new();
    private const float BurnDelay = 0.5f;
    [Attributes.GameModuleInitializer]
    public static void InitBurning() => Burning.Clear();

    private void BurnNow(PlayerControl target)
    {
        if (!GameStates.IsInTask || !Player.IsAlive() || target == null || !target.IsAlive() || target.Data == null || target.Data.Disconnected
            || VentBooter.IsInVent(target) || target.inMovingPlat || target.onLadder || target.MyPhysics.Animations.IsPlayingAnyLadderAnimation())
        {
            Logger.Info($"{Player.GetNameWithRole()} : 炎が届く前に {target?.GetNameWithRole()} を焼けなくなった", nameof(NineTailedFox));
            return;
        }
        var position = target.GetTruePosition();
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        var oldReason = state.DeathReason;
        state.DeathReason = CustomDeathReason.Torched;
        // 遠くからのキルなので、相手の自殺の形で倒す(ガード・役職のキル防止などは普通のキルと同じく効く)
        burning = true;
        try { CustomRoleManager.OnCheckMurder(Player, target, target, target, killerMyselfInvoke: true); }
        finally { burning = false; }
        if (target.IsAlive())
        {
            // 防がれた時は死因を戻す
            state.DeathReason = oldReason;
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} を焼き殺せなかった", nameof(NineTailedFox));
        }
        else
        {
            Logger.Info($"{Player.GetNameWithRole()} が {target.GetNameWithRole()} を妖術で焼き殺した", nameof(NineTailedFox));
            BurnMarks.Add(position, OptionBurnTurns.GetInt());
        }
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>焼かれている人の名前を、体を包む炎の絵にする (全員の画面・WaveCannonBeam.TryGetName から)</summary>
    public static bool TryGetBurnName(PlayerControl target, out string name)
    {
        name = null;
        if (target == null || !Burning.Contains(target.PlayerId)) return false;
        name = flameArt ??= FlameArt();
        return true;
    }
    private static string flameArt, foxfireArt;

    private static string FlameArt()
    {
        // 赤い大きな炎の舌 → 橙の舌 2 本 → 黄色の芯 → 白い芯。足もとに橙の光
        var y = Modules.NameArt.Body;
        return new Modules.NameArt.Builder()
            .Put("●", "#f508", 4.2f, 0f, y + 0.2f)
            .Put("▲", "#e31", 3f, 0f, y + 0.9f)
            .Put("▲", "#f71", 2.2f, -0.6f, y + 0.4f, 14f)
            .Put("▲", "#f71", 2.2f, 0.6f, y + 0.4f, -14f)
            .Put("▲", "#fb3", 1.6f, 0f, y + 0.2f)
            .Put("▲", "#ffd", 0.8f, 0f, y - 0.2f)
            .Put("●", "#fc6", 0.35f, -0.8f, y + 3f)
            .Put("●", "#fc6", 0.25f, 0.7f, y + 3.6f)
            .Build();
    }

    /// <summary>妖術をかけた相手の頭の上の青い狐火 (九尾の狐の画面だけ・NameArt.Decorate から)</summary>
    public static string FoxfireArt(PlayerControl seer, PlayerControl target)
    {
        if (seer == null || target == null || seer.GetRoleClass() is not NineTailedFox fox || fox.cursedId != target.PlayerId || !target.IsAlive()) return null;
        return foxfireArt ??= new Modules.NameArt.Builder()
            .Put("●", "#39f5", 2.4f, 0f, 1.75f)
            .Put("▲", "#39f9", 0.7f, -0.3f, 2.05f, 22f)
            .Put("▲", "#39f9", 0.7f, 0.3f, 2.05f, -22f)
            .Put("●", "#4af", 1.05f, 0f, 1.55f)
            .Put("▲", "#6cf", 0.95f, 0f, 2.15f)
            .Put("●", "#eff", 0.45f, 0f, 1.5f)
            .Build();
    }

    // ===== 表示 =====
    /// <summary>妖術をかけた相手には、自分にだけ見える印を付ける (会議の時だけ。タスク中は頭の上の狐火)</summary>
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (!isForMeeting || seer != Player || seen.PlayerId != cursedId || !seen.IsAlive()) return "";
        return Utils.ColorString(RoleInfo.RoleColor, "◎");
    }

    // ===== 勝利 =====
    /// <summary>
    /// 盤面が九尾の狐と、キルできない人の 2 人(または九尾の狐だけ)になったか。
    /// ほかのキル陣営(インポスター・ジャッカル・海賊)が残っている時は勝てない
    /// </summary>
    public static bool CanWinNow()
    {
        var alive = Main.AllAlivePlayerControls.Where(pc => !pc.Is(CountTypes.OutOfGame)).ToList();
        var foxes = alive.Where(pc => pc.Is(CustomRoles.NineTailedFox)).ToList();
        if (foxes.Count == 0) return false;
        var others = alive.Where(pc => !pc.Is(CustomRoles.NineTailedFox)).ToList();
        if (others.Count == 0) return true;
        if (others.Count > 1) return false;
        var other = others[0];
        // 白狐のキルボタンは満腹ゲージなのでキル役ではない
        return !other.CanUseKillButton() || other.Is(CustomRoles.KitsuneSpirit);
    }
}

/// <summary>
/// 九尾の狐が焼き殺した場所に残す「焼き跡」。ダミー(CustomNetObject)で出す。ホストだけが持つ。
/// 会議の前にダミーは消えるので、会議の後に残りターン数を 1 減らして、残っていれば出し直す
/// </summary>
public static class BurnMarks
{
    private const string Sprite = "<color=#ff5a1f>焼け跡</color>";

    private sealed class Mark
    {
        public Vector2 Position;
        public int TurnsLeft;
        public CustomNetObject Object;
    }

    private static readonly List<Mark> marks = new();
    /// <summary>会議の後の処理は 1 回の会議で 2 回呼ばれるので、ターンを減らすのは会議ごとに 1 回だけにする</summary>
    private static bool turnPending;

    [Attributes.GameModuleInitializer]
    public static void Init()
    {
        marks.Clear();
        turnPending = false;
        CustomNetObject.HiddenForMeeting -= OnHiddenForMeeting;
        CustomNetObject.HiddenForMeeting += OnHiddenForMeeting;
    }

    private static void OnHiddenForMeeting()
    {
        foreach (var mark in marks) mark.Object = null;
        turnPending = true;
    }

    public static void Add(Vector2 position, int turns)
    {
        if (!AmongUsClient.Instance.AmHost || turns <= 0) return;
        var mark = new Mark { Position = position, TurnsLeft = turns };
        mark.Object = CustomNetObject.Create(Sprite, position, CustomNetObject.ColorBlack);
        marks.Add(mark);
    }

    /// <summary>会議の後に 1 回呼ぶ。ターンを 1 減らし、残っている焼き跡を出し直す</summary>
    public static void AfterMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || marks.Count == 0) return;
        var countDown = turnPending;
        turnPending = false;
        foreach (var mark in marks.ToArray())
        {
            if (countDown) mark.TurnsLeft--;
            if (mark.TurnsLeft <= 0)
            {
                mark.Object?.Despawn();
                marks.Remove(mark);
                continue;
            }
            if (mark.Object == null || mark.Object.IsGone)
                mark.Object = CustomNetObject.Create(Sprite, mark.Position, CustomNetObject.ColorBlack);
        }
    }
}
