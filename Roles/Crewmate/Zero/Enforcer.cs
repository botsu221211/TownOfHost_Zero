using System.Collections.Generic;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// 執行官 / Enforcer (TOH_Zero オリジナル・ファントム置き換えのクルー。本人の画面でだけインポスター)
///   ペット = 銃を構える・しまう
///   ファントム = しまっている時は構える。構えている時は向いている方へ撃つ (弾は見えない)
/// ・弾は向いている方へまっすぐ飛び、最初に当たった 1 人だけに当たって消える (壁で止まる)
/// ・クルー以外に当たると倒す。クルーに当たると自分が死ぬ (設定で相手も死ぬ)
/// ・撃つたびに全員の画面が赤く光る (キルフラッシュ)
/// ・倒すまでは連射の間隔で撃ち続けられる。倒すとクールダウン (ファントムのボタンに出る) をため直す
/// ・弾は最初に設定の数だけ持ち、時間で 1 発ずつ戻る
/// ・キルボタン・ベント・サボタージュは使えない。タスクは無い (クルーのタスクの数に入らない)
/// </summary>
public sealed partial class Enforcer : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Enforcer),
            player => new Enforcer(player),
            CustomRoles.Enforcer,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3000,
            SetupOptionItem,
            "執行官",
            "#d9a23a",
            isDesyncImpostor: true
        );
    public Enforcer(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        ammo = Mathf.Min(OptionStartAmmo.GetInt(), OptionMaxAmmo.GetInt());
        drawn = false;
        facing = Vector2.right;
    }

    private static OptionItem OptionCooldown;
    private static OptionItem OptionFireInterval;
    private static OptionItem OptionStartAmmo;
    private static OptionItem OptionMaxAmmo;
    private static OptionItem OptionReloadTime;
    private static OptionItem OptionRange;
    private static OptionItem OptionMisfireKillsTarget;
    enum OptionName
    {
        EnforcerCooldown,
        EnforcerFireInterval,
        EnforcerStartAmmo,
        EnforcerMaxAmmo,
        EnforcerReloadTime,
        EnforcerRange,
        EnforcerMisfireKillsTarget,
    }

    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.EnforcerCooldown, new(2.5f, 120f, 2.5f), 25f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionFireInterval = FloatOptionItem.Create(RoleInfo, 11, OptionName.EnforcerFireInterval, new(0.5f, 10f, 0.5f), 1f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionStartAmmo = IntegerOptionItem.Create(RoleInfo, 12, OptionName.EnforcerStartAmmo, new(0, 30, 1), 10, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionMaxAmmo = IntegerOptionItem.Create(RoleInfo, 13, OptionName.EnforcerMaxAmmo, new(1, 30, 1), 10, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionReloadTime = FloatOptionItem.Create(RoleInfo, 14, OptionName.EnforcerReloadTime, new(0f, 120f, 2.5f), 15f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRange = FloatOptionItem.Create(RoleInfo, 15, OptionName.EnforcerRange, new(1f, 20f, 0.5f), 6f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionMisfireKillsTarget = BooleanOptionItem.Create(RoleInfo, 16, OptionName.EnforcerMisfireKillsTarget, false, false);
    }

    /// <summary>弾の太さ (弾の線からこれだけ離れた人まで当たる)</summary>
    private const float HitWidth = 0.45f;

    private int ammo;
    private bool drawn;
    private Vector2 facing;
    private Vector2 lastPos;
    private float lastPosAt;
    /// <summary>この時刻まで撃てない (倒した後のクールダウン。0 = まだ決めていない)</summary>
    private float readyAt;
    /// <summary>ファントムのボタンにクールダウンを出している (明けたら連射の間隔に戻す)</summary>
    private bool buttonShowsReload;
    private int syncStamp;
    private float regenTimer;
    private int shownStep = -1;
    /// <summary>通報から会議の後まで。会議の画面が出るまでの間に、試合中の名前 (銃付き) を送り直して会議の名前を上書きしないように</summary>
    private bool meeting;

    private bool Reloading => Time.time < readyAt;
    private int MaxAmmo => OptionMaxAmmo.GetInt();

    /******** ボタン (キル・ベント・サボタージュは使えない) ********/
    public bool IsKiller => false;
    public bool CanUseKillButton() => false;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    // 本人の画面のキルボタンは消せないので、押せないほど長い待ちにしておく (押してもホストが止める)
    public float CalculateKillCooldown() => 999f;
    public void OnCheckMurderAsKiller(MurderInfo info) => info.DoKill = false;
    public override string GetAbilityButtonText() => drawn ? "発射" : "構える";

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // ふだんは連射の間隔。倒した後は残りのクールダウンをボタンに出す
        AURoleOptions.PhantomCooldown = Reloading ? Mathf.Max(OptionFireInterval.GetFloat(), readyAt - Time.time) : OptionFireInterval.GetFloat();
        opt.SetVision(false);
    }

    // ペット: 構える・しまう
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => 0.5f;
    public override void OnPet()
    {
        if (!GameStates.IsInTask) return;
        SetDrawn(!drawn);
    }

    // ファントム (透明にはならない): しまっていれば構える、構えていれば撃つ
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f;
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        if (!drawn) SetDrawn(true);
        else Fire();
        return false;
    }

    private void SetDrawn(bool on)
    {
        if (drawn == on || meeting || !Player.IsAlive()) return;
        drawn = on;
        Logger.Info($"{Player.GetNameWithRole()} : 銃を{(on ? "構えた" : "しまった")}", nameof(Enforcer));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /******** 撃つ ********/
    private void Fire()
    {
        if (meeting || Reloading || ammo <= 0) return;
        ammo--;
        if (ammo < MaxAmmo && regenTimer <= 0f) regenTimer = OptionReloadTime.GetFloat();
        // 撃ったことを全員に知らせる
        foreach (var pc in Main.AllPlayerControls)
            if (pc != null && !CustomNetObject.Is(pc)) pc.KillFlash();
        MuzzleFlash();
        var target = FindTarget();
        Logger.Info($"{Player.GetNameWithRole()} : 撃った (残り {ammo} 発) → {(target == null ? "外れ" : target.GetNameWithRole())}", nameof(Enforcer));
        if (target != null) Hit(target);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>向いている方へまっすぐ。弾の線の近くにいて、壁越しでない人のうち、一番手前の 1 人</summary>
    private PlayerControl FindTarget()
    {
        var me = Player.GetTruePosition();
        var dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        var range = OptionRange.GetFloat();
        PlayerControl best = null;
        var bestAlong = float.MaxValue;
        foreach (var t in Main.AllAlivePlayerControls)
        {
            if (t == null || t.PlayerId == Player.PlayerId || CustomNetObject.Is(t) || t.inVent) continue;
            var d = t.GetTruePosition() - me;
            var along = Vector2.Dot(d, dir);
            if (along < -0.1f || along > range || along >= bestAlong) continue;
            if ((d - dir * along).magnitude > HitWidth) continue;
            if (PhysicsHelpers.AnythingBetween(me, t.GetTruePosition(), Constants.ShipAndObjectsMask, false)) continue;
            best = t;
            bestAlong = along;
        }
        return best;
    }

    private void Hit(PlayerControl target)
    {
        // クルーに当たったら自分が死ぬ (シェリフと同じ)
        if (!Modules.BrawlMode.InGame && target.GetCustomRole().IsCrewmate()) // 大乱闘では誰を撃ってもいい
        {
            Logger.Info($"{Player.GetNameWithRole()} : クルーの {target.GetNameWithRole()} を撃ったので死ぬ", nameof(Enforcer));
            if (OptionMisfireKillsTarget.GetBool()) Kill(target);
            MyState.DeathReason = CustomDeathReason.Misfire;
            Player.RpcMurderPlayer(Player);
            return;
        }
        // ガード (ガーディング・メディックなど) に止められたら、弾はそこで消える (クールダウンはため直さない)
        var info = new MurderInfo(Player, target, Player, target);
        if (!CustomRoleManager.RunGuards(info, target.GetRoleClass()) || !info.CanKill || !info.DoKill)
        {
            Logger.Info($"{Player.GetNameWithRole()} の弾が {target.GetNameWithRole()} のガードに止められた", nameof(Enforcer));
            return;
        }
        Kill(target);
        // 倒したらクールダウンをため直す
        readyAt = Time.time + OptionCooldown.GetFloat();
        SyncButton();
    }

    /// <summary>撃たれた人が自分で倒れる形にする (執行官の所へ体が移らないように)。キルされた時の能力には執行官が撃ったと伝える</summary>
    private void Kill(PlayerControl target)
    {
        PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Shot;
        target.SetRealKiller(Player);
        CustomRoleManager.CheckMurderInfos[target.PlayerId] = new MurderInfo(Player, target, target, target);
        target.RpcMurderPlayer(target);
        Logger.Info($"{Player.GetNameWithRole()} が {target.GetNameWithRole()} を撃ち倒した", nameof(Enforcer));
    }

    /// <summary>
    /// ファントムのボタンの待ちを合わせる。押した直後は本人に役職を送り直してボタンを戻している (1 秒弱かかる) ので、それが済んでから送る
    /// </summary>
    private void SyncButton()
    {
        var stamp = ++syncStamp;
        buttonShowsReload = Reloading;
        _ = new LateTask(() =>
        {
            if (stamp != syncStamp || Player == null || !Player.IsAlive() || !GameStates.IsInTask) return;
            Player.MarkDirtySettings();
            _ = new LateTask(() =>
            {
                if (stamp == syncStamp && Player != null && Player.IsAlive() && GameStates.IsInTask) Player.RpcResetAbilityCooldown();
            }, 0.2f, "Enforcer.ResetButton");
        }, 1.0f, "Enforcer.SyncButton");
    }

    /******** 毎フレーム ********/
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || meeting) return;
        if (!Player.IsAlive()) { TickGun(Time.time); return; } // 死んだら銃を消す
        var now = Time.time;
        // 試合の始め: クールダウンから
        if (readyAt <= 0f)
        {
            readyAt = now + OptionCooldown.GetFloat();
            SyncButton();
        }
        // クールダウンが明けたら、ボタンの待ちを連射の間隔に戻す (ボタンの数字はもう 0 になっている)
        if (buttonShowsReload && !Reloading)
        {
            buttonShowsReload = false;
            Player.MarkDirtySettings();
        }
        // 向き = 直前に歩いた向き (立ち止まっていれば最後に歩いた向き)
        if (now - lastPosAt >= 0.05f)
        {
            var pos = Player.GetTruePosition();
            var d = pos - lastPos;
            if (lastPosAt > 0f && d.sqrMagnitude > 0.0006f && d.sqrMagnitude < 4f) facing = d.normalized;
            lastPos = pos;
            lastPosAt = now;
        }
        // 弾が 1 発ずつ戻る (0 秒なら戻らない)
        if (ammo < MaxAmmo && OptionReloadTime.GetFloat() > 0f)
        {
            if (regenTimer <= 0f) regenTimer = OptionReloadTime.GetFloat();
            regenTimer -= Time.fixedDeltaTime;
            if (regenTimer <= 0f)
            {
                ammo++;
                regenTimer = ammo < MaxAmmo ? OptionReloadTime.GetFloat() : 0f;
            }
        }
        TickGun(now);
        var step = ammo * 1000 + (Reloading ? Mathf.CeilToInt(readyAt - now) : 0) + (drawn ? 500 : 0);
        if (step != shownStep)
        {
            shownStep = step;
            Utils.NotifyRoles(SpecifySeer: Player);
        }
    }

    /******** 会議 ********/
    // 通報の時 (会議の名前を送る前) に銃をしまう。会議の画面が出る (OnStartMeeting) のを待つと、その間に試合中の名前を送ってしまう
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        meeting = true;
        drawn = false;
        syncStamp++;
        ForgetGun();
    }
    public override void AfterMeetingTasks()
    {
        meeting = false;
        if (!AmongUsClient.Instance.AmHost || Player == null || !Player.IsAlive()) return;
        readyAt = Time.time + OptionCooldown.GetFloat();
        SyncButton();
    }

    /******** 表示 ********/
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || isForMeeting || !Player.IsAlive()) return "";
        string state;
        if (!drawn) state = "銃をしまっている (ペットかファントムで構える)";
        else if (ammo <= 0) state = "<color=#ff6666>弾切れ</color>";
        else if (Reloading) state = $"構え・クールダウン {Mathf.CeilToInt(readyAt - Time.time)}秒";
        else state = "構え (ファントムで撃つ)";
        return Utils.ColorString(RoleInfo.RoleColor, state);
    }

    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(ammo > 0 ? RoleInfo.RoleColor : Color.gray, $"({ammo}/{MaxAmmo})");
}
