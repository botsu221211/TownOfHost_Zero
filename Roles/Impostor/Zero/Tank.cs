using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Modules;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// タンク / Tank (TOH_Zero・ネタ役)
/// ・ファントムのボタンで戦車に乗る。乗っている間は遅くなり、ぶつかった人を轢き殺す (設定)
/// ・乗っている間にペットを撫でると、向いている方へ弾を撃つ。弾は人か壁に当たると爆発し、範囲内の人を倒す
/// ・もう一度ファントムのボタン・弾切れ・時間切れ・会議・ベント・死亡で降りる (降りた時に乗り込みのクールが始まる)
/// ・インポスター陣営には轢きも爆発も当たらない
/// ・乗り込みとキルのクールを同期する (設定・初期はオン): キルボタンでキルしたら乗り込みのクールも、乗り込んだらキルクールもリセット
/// 見た目: 戦車・弾・爆発はダミー (CustomNetObject)。本人は戦車の上に顔を出す
/// ダミーはこの役職全体で 5 体まで (タンクが 1 人なら 戦車 1・弾 3・爆発 1)。会議で消えるので会議の後に出し直す
/// </summary>
public sealed class Tank : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Tank),
            player => new Tank(player),
            CustomRoles.Tank,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3200,
            SetupOptionItem,
            "タンク"
        );
    public Tank(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        Instances.Add(this);
    }
    public override void OnDestroy()
    {
        GetOff(false);
        ReleaseDummies();
        Instances.Remove(this);
        if (Instances.Count == 0)
        {
            blast?.Despawn();
            blast = null;
        }
    }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionBoardCooldown;
    private static OptionItem OptionRunOver;
    private static OptionItem OptionRideTime;
    private static OptionItem OptionSpeed;
    private static OptionItem OptionBlastRange;
    private static OptionItem OptionAmmo;
    private static OptionItem OptionSyncCooldown;
    enum OptionName
    {
        TankBoardCooldown,
        TankRunOver,
        TankRideTime,
        TankSpeed,
        TankBlastRange,
        TankAmmo,
        TankSyncCooldown,
    }
    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionBoardCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.TankBoardCooldown, new(0f, 180f, 0.5f), 40f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRunOver = BooleanOptionItem.Create(RoleInfo, 12, OptionName.TankRunOver, true, false);
        OptionRideTime = FloatOptionItem.Create(RoleInfo, 13, OptionName.TankRideTime, new(5f, 180f, 0.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSpeed = FloatOptionItem.Create(RoleInfo, 14, OptionName.TankSpeed, new(0f, 1f, 0.25f), 0.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionBlastRange = FloatOptionItem.Create(RoleInfo, 15, OptionName.TankBlastRange, new(0.5f, 10f, 0.5f), 2f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionAmmo = IntegerOptionItem.Create(RoleInfo, 16, OptionName.TankAmmo, new(1, 20, 1), 5, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionSyncCooldown = BooleanOptionItem.Create(RoleInfo, 17, OptionName.TankSyncCooldown, true, false);
    }

    /******** 決まった数 ********/
    private const int MaxDummies = 5;
    /// <summary>ダミーの位置 (体の真ん中) は、当たり判定の位置 (足元) からこれだけ上</summary>
    private const float DummyOffsetY = 0.36f;
    /// <summary>戦車は本人より少し下に置く (前に描かれて、本人の顔だけが上に出る)</summary>
    private const float TankDrop = 0.12f;
    private const float RunOverRadius = 0.7f;
    private const float ShellSpeed = 7f, ShellRange = 14f, ShellHitRadius = 0.45f, ShellMuzzle = 0.6f;
    private const float MoveGap = 0.1f, LookGap = 0.5f, BlastShowTime = 0.7f, GetOnGuard = 0.8f;
    private const byte ColorGreen = 2, ColorOrange = 4, ColorYellow = 5;
    private static readonly Vector2 Far = new(60f, 60f);

    // 戦車の絵 (名前の文字で描く)。右向き・左向き。本編のフォントにある文字 (JIS の記号) だけを使う
    private const string TankRight =
        "<size=300%><line-height=62%><color=#3f4f1e>　■■</color><color=#2a3314>━━━</color>\n" +
        "<color=#556b2f>◢■■■■■◣</color>\n" +
        "<color=#2b2b2b>◎◎◎◎◎</color></line-height></size>";
    private const string TankLeft =
        "<size=300%><line-height=62%><color=#2a3314>━━━</color><color=#3f4f1e>■■　</color>\n" +
        "<color=#556b2f>◢■■■■■◣</color>\n" +
        "<color=#2b2b2b>◎◎◎◎◎</color></line-height></size>";
    // ダミーは豆の体の上に文字を重ねて描くので、文字が小さいと豆の体がはみ出して見える。体を覆う大きさ (グローブと同じ 500%) にして、体の色も弾にそろえる
    private const string ShellSprite = "<size=500%><color=#ffd23f>●</color></size>";
    private static string BlastSprite(float range) => $"<size={Mathf.Max(600, Mathf.RoundToInt(300f * range))}%><color=#ff7a1a>＊</color></size>";

    private static readonly List<Tank> Instances = new();
    /// <summary>爆発のダミー (タンク全員で 1 体)</summary>
    private static CustomNetObject blast;
    private static float blastHideAt;

    /******** この人の状態 ********/
    private bool riding;
    private float rideUntil, boardedAt;
    private int ammo;
    private float baseSpeed;
    private Vector2 facing = Vector2.right;
    private Vector2 lastPos;
    private float lastPosAt, moveAt, lookAt;
    private bool lookRight = true;
    private CustomNetObject body;
    private Vector2 bodySent;
    private readonly List<CustomNetObject> shellObjs = new();
    private readonly List<Shell> shells = new();
    private bool dummiesMade;
    /// <summary>轢こうとした人 → 次に轢けるようになる時刻 (ガードに止められた人を毎フレーム轢かないように)</summary>
    private readonly Dictionary<byte, float> runOverAt = new();
    private int shownSecond = -1;

    private sealed class Shell
    {
        public Vector2 Pos, Dir;
        public float Traveled;
        public CustomNetObject Obj;
    }

    /******** ボタン ********/
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = Mathf.Max(0.1f, OptionBoardCooldown.GetFloat());
    public override string GetAbilityButtonText() => riding ? "降りる" : "乗り込む";

    // ファントム (透明にはならない): 乗る・降りる
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルクールは変えない
        // 乗っている間は、すぐ降りられるようにボタンのクールを始めない (降りた時に始める)
        canResetAbilityCooldown = false;
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        if (riding)
        {
            if (Time.time - boardedAt >= GetOnGuard) GetOff(true);
        }
        else if (!Player.inVent && !Player.onLadder && !Player.inMovingPlat) GetOn();
        return false;
    }

    // ペット: 乗っている間は弾を撃つ
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => 0.6f;
    public override void OnPet()
    {
        if (!riding || !GameStates.IsInTask || ammo <= 0) return;
        Fire();
    }

    /// <summary>乗り込みとキルのクールを同期する (設定): キルボタンでキルしたら乗り込みのクールもリセット (乗っている間は降りた時に始まるので何もしない)</summary>
    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!OptionSyncCooldown.GetBool() || info.IsSuicide || riding || !Player.IsAlive()) return;
        Player.RpcResetAbilityCooldown();
    }

    /******** 乗る・降りる ********/
    private void GetOn()
    {
        EnsureDummies();
        riding = true;
        boardedAt = Time.time;
        rideUntil = Time.time + OptionRideTime.GetFloat();
        ammo = OptionAmmo.GetInt();
        baseSpeed = Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var s) ? s : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);
        Main.AllPlayerSpeed[Player.PlayerId] = Mathf.Max(Main.MinSpeed, baseSpeed * OptionSpeed.GetFloat());
        Player.MarkDirtySettings();
        lookRight = facing.x >= 0f;
        body?.SetLook(ColorGreen, lookRight ? TankRight : TankLeft);
        lookAt = Time.time;
        MoveBody(true);
        // 乗り込みとキルのクールを同期する (設定): 乗り込んだらキルクールもリセット
        if (OptionSyncCooldown.GetBool()) Player.SetKillCooldown();
        Logger.Info($"{Player.GetNameWithRole()} : 戦車に乗った (弾 {ammo})", nameof(Tank));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>降りる。startCooldown なら乗り込みのクールを始める</summary>
    private void GetOff(bool startCooldown)
    {
        if (!riding || Player == null) return;
        riding = false;
        Main.AllPlayerSpeed[Player.PlayerId] = baseSpeed;
        if (Player != null && Player.IsAlive())
        {
            Player.MarkDirtySettings();
            if (startCooldown) Player.RpcResetAbilityCooldown();
        }
        body?.MoveTo(Far);
        bodySent = Far;
        Logger.Info($"{Player.GetNameWithRole()} : 戦車から降りた", nameof(Tank));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /******** 弾 ********/
    private void Fire()
    {
        ammo--;
        var dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        var start = Player.GetTruePosition() + dir * ShellMuzzle;
        // 砲口が壁の中なら、その場で爆発する
        if (PhysicsHelpers.AnyNonTriggersBetween(Player.GetTruePosition(), dir, ShellMuzzle, Constants.ShipAndObjectsMask))
            Explode(Player.GetTruePosition());
        else
        {
            var shell = new Shell { Pos = start, Dir = dir, Obj = shellObjs.FirstOrDefault(o => o != null && !o.IsGone && shells.All(s => s.Obj != o)) };
            shell.Obj?.MoveTo(start + new Vector2(0f, DummyOffsetY));
            shells.Add(shell);
        }
        Logger.Info($"{Player.GetNameWithRole()} : 弾を撃った (残り {ammo})", nameof(Tank));
        if (ammo <= 0) GetOff(true); // 弾切れで降りる (撃った弾はそのまま飛ぶ)
        else Utils.NotifyRoles(SpecifySeer: Player);
    }

    private void TickShells(float dt, bool sendMove)
    {
        for (var i = shells.Count - 1; i >= 0; i--)
        {
            var s = shells[i];
            var step = ShellSpeed * dt;
            Vector2? hitAt = null;
            if (PhysicsHelpers.AnyNonTriggersBetween(s.Pos, s.Dir, step, Constants.ShipAndObjectsMask)) hitAt = s.Pos;
            else
            {
                var next = s.Pos + s.Dir * step;
                foreach (var t in Main.AllAlivePlayerControls)
                {
                    if (!CanHit(t)) continue;
                    if (DistanceToSegment(t.GetTruePosition(), s.Pos, next) <= ShellHitRadius) { hitAt = t.GetTruePosition(); break; }
                }
                s.Pos = next;
                s.Traveled += step;
                if (hitAt == null && s.Traveled >= ShellRange) hitAt = s.Pos;
            }
            if (hitAt is Vector2 at)
            {
                shells.RemoveAt(i);
                s.Obj?.MoveTo(Far);
                Explode(at);
            }
            else if (sendMove) s.Obj?.MoveTo(s.Pos + new Vector2(0f, DummyOffsetY));
        }
    }

    private void Explode(Vector2 at)
    {
        var range = OptionBlastRange.GetFloat();
        if (blast != null && !blast.IsGone)
        {
            blast.SetLook(ColorOrange, BlastSprite(range));
            blast.MoveTo(at + new Vector2(0f, DummyOffsetY));
            blastHideAt = Time.time + BlastShowTime;
        }
        var killed = 0;
        foreach (var t in Main.AllAlivePlayerControls.ToArray())
        {
            if (!CanHit(t, bomb: true)) continue;
            var p = t.GetTruePosition();
            if (Vector2.Distance(at, p) > range) continue;
            if (PhysicsHelpers.AnythingBetween(at, p, Constants.ShipAndObjectsMask, false)) continue; // 壁の向こうには届かない
            if (Kill(t, CustomDeathReason.Bombed)) killed++;
        }
        Logger.Info($"{Player.GetNameWithRole()} の弾が爆発 (倒した人 {killed})", nameof(Tank));
        if (killed > 0) Player.KillFlash();
    }

    /******** 倒す ********/
    /// <summary>轢き・爆発が当たる人 (自分・インポスター陣営・ダミー・ベントの中などは当たらない)</summary>
    /// <remarks>期間限定(クリスマス)の「ラバーズは爆破でしか死なない」の時は、爆発だけ当たる</remarks>
    private bool CanHit(PlayerControl t, bool bomb = false)
        => t != null && t.IsAlive() && t.PlayerId != Player.PlayerId && !CustomNetObject.Is(t)
            && !t.inVent && !t.inMovingPlat && (BrawlMode.InGame || t.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor)
            && (bomb || !(Christmas.LoversBombOnly && Christmas.IsProtectedLover(t)));

    private bool Kill(PlayerControl target, CustomDeathReason reason)
    {
        if (target == null || !target.IsAlive()) return false;
        var info = new MurderInfo(Player, target, Player, target);
        if (!CustomRoleManager.RunGuards(info, target.GetRoleClass()) || !info.CanKill || !info.DoKill)
        {
            Logger.Info($"{Player.GetNameWithRole()} の攻撃が {target.GetNameWithRole()} のガードに止められた", nameof(Tank));
            return false;
        }
        PlayerState.GetByPlayerId(target.PlayerId).DeathReason = reason;
        // 倒した人が相手の所へ移らないように、相手が自分で倒れる形にする (キルされた時の能力にはタンクが倒したと伝える)
        target.SetRealKiller(Player);
        CustomRoleManager.CheckMurderInfos[target.PlayerId] = new MurderInfo(Player, target, target, target);
        target.RpcMurderPlayer(target);
        return true;
    }

    private void RunOver()
    {
        var me = Player.GetTruePosition();
        foreach (var t in Main.AllAlivePlayerControls.ToArray())
        {
            if (!CanHit(t) || t.onLadder) continue;
            if (Vector2.Distance(me, t.GetTruePosition()) > RunOverRadius) continue;
            if (runOverAt.TryGetValue(t.PlayerId, out var at) && Time.time < at) continue;
            runOverAt[t.PlayerId] = Time.time + 1f;
            if (Kill(t, CustomDeathReason.Kill))
            {
                Logger.Info($"{Player.GetNameWithRole()} が {t.GetNameWithRole()} を轢いた", nameof(Tank));
                Player.KillFlash();
            }
        }
    }

    /******** 毎フレーム ********/
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        if (!dummiesMade && Player.IsAlive()) EnsureDummies();
        var now = Time.time;

        // 向き: 動いた方向 (止まっている間は前の向き)
        if (now - lastPosAt >= 0.1f)
        {
            var pos = Player.GetTruePosition();
            var d = pos - lastPos;
            if (lastPosAt > 0f && d.sqrMagnitude > 0.0025f && d.sqrMagnitude < 4f) facing = d.normalized;
            lastPos = pos;
            lastPosAt = now;
        }

        var sendMove = now >= moveAt;
        if (sendMove) moveAt = now + MoveGap;

        if (riding)
        {
            if (!Player.IsAlive() || Player.inVent) GetOff(Player.IsAlive());
            else if (now >= rideUntil) GetOff(true);
            else
            {
                if (OptionRunOver.GetBool()) RunOver();
                if (sendMove) MoveBody(false);
                // 左右の向きが変わったら戦車の絵を変える (見た目を送り直すのは重いので 0.5 秒に 1 回まで)
                var right = facing.x >= 0f;
                if (right != lookRight && Mathf.Abs(facing.x) > 0.3f && now - lookAt >= LookGap)
                {
                    lookRight = right;
                    lookAt = now;
                    body?.SetLook(ColorGreen, lookRight ? TankRight : TankLeft);
                }
                var sec = Mathf.CeilToInt(rideUntil - now);
                if (sec != shownSecond) { shownSecond = sec; Utils.NotifyRoles(SpecifySeer: Player); }
            }
        }
        if (shells.Count > 0) TickShells(Time.fixedDeltaTime, sendMove);
        if (blast != null && blastHideAt > 0f && now >= blastHideAt && Instances.Count > 0 && Instances[0] == this)
        {
            blastHideAt = 0f;
            blast.MoveTo(Far);
        }
    }

    private void MoveBody(bool force)
    {
        if (body == null || body.IsGone) return;
        var pos = Player.GetTruePosition() + new Vector2(0f, DummyOffsetY - TankDrop);
        if (!force && (pos - bodySent).sqrMagnitude < 0.0016f) return;
        bodySent = pos;
        body.MoveTo(pos);
    }

    /******** ダミー ********/
    /// <summary>
    /// ダミーを用意する (すぐには映らない。イントロ明け 13 秒・会議明け 10 秒の決まりを満たしてから出る)。
    /// この役職全体で 5 体まで: タンク 1 人 → 戦車 1・弾 3・爆発 1 / 2 人 → 戦車 1・弾 1 ずつ・爆発 1 / 3 人以上 → 戦車だけ (4 人目まで)・爆発 1
    /// </summary>
    private void EnsureDummies()
    {
        if (dummiesMade || !AmongUsClient.Instance.AmHost) return;
        dummiesMade = true;
        var index = Instances.IndexOf(this);
        var count = Instances.Count;
        var bulletsEach = count == 1 ? 3 : count == 2 ? 1 : 0;
        if (index < MaxDummies - 1 && (body == null || body.IsGone))
            body = CustomNetObject.Create(TankRight, Far, ColorGreen);
        bodySent = Far;
        shellObjs.RemoveAll(o => o == null || o.IsGone);
        while (shellObjs.Count < bulletsEach)
        {
            var o = CustomNetObject.Create(ShellSprite, Far, ColorYellow);
            if (o == null) break;
            shellObjs.Add(o);
        }
        if (blast == null || blast.IsGone)
            blast = CustomNetObject.Create(BlastSprite(OptionBlastRange.GetFloat()), Far, ColorOrange);
        if (riding) MoveBody(true);
    }

    private void ReleaseDummies()
    {
        body?.Despawn();
        body = null;
        foreach (var o in shellObjs) o?.Despawn();
        shellObjs.Clear();
        dummiesMade = false;
    }

    /******** 会議 ********/
    public override void OnStartMeeting()
    {
        GetOff(false);
        shells.Clear();
        runOverAt.Clear();
        // ダミーは会議の前に全部消える (CustomNetObject.HideForMeeting)。会議の後に出し直す
        body = null;
        shellObjs.Clear();
        blast = null;
        blastHideAt = 0f;
        dummiesMade = false;
    }
    public override void AfterMeetingTasks()
    {
        if (Player.IsAlive()) EnsureDummies();
        else ReleaseDummies();
    }
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        GetOff(false);
        ReleaseDummies();
    }

    /******** 表示 ********/
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || !riding || seer == null || seer.PlayerId != Player.PlayerId || (seen != null && seen.PlayerId != Player.PlayerId)) return "";
        var left = Mathf.Max(0, Mathf.CeilToInt(rideUntil - Time.time));
        var max = OptionAmmo.GetInt();
        var bullets = new string('●', Mathf.Max(0, ammo)) + new string('○', Mathf.Max(0, max - ammo));
        return $"<color=#9acd32>戦車 残り{left}秒</color>  <color=#ffd23f>弾 {bullets}</color>  <color=#bbbbbb>(ペットで撃つ)</color>";
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var len = ab.sqrMagnitude;
        if (len < 0.000001f) return Vector2.Distance(p, a);
        var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len);
        return Vector2.Distance(p, a + ab * t);
    }
}
