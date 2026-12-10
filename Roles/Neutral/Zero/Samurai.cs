using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Attributes;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Neutral;

/// <summary>
/// サムライ / Samurai (TOH_Zero・MoreRolesPlus から移植)
/// 設計は docs/サムライ移植案.md。ホストMODなので、なぞりの代わりに本編のボタンで斬る:
///   ペット(いつでも押せる) = 納刀中は居合(抜きながら斬る)、抜刀中は向いている方を斬る
///   キル(近くに人がいる時) = その人の向きへ斬る(納刀中なら居合)
///   ファントム = 納刀中は斬らずに抜く、抜刀中は踏み込み。抜刀中に設定秒数立ち止まると自動で納刀
/// ・斬ると当たった人と立ち合いになり、体力(100)が減る。0 で倒れる。刀を振るたびに「気」が減り、尽きると少し振れない
/// ・居合の溜め = 納刀して立ち止まっている秒数 (3 秒で溜め切り)。溜め切ったペットの居合は、立ち合いの外の人・戦えない人を一太刀で倒す
/// ・必殺技: 道を決めた後に 1 回、溜め切った居合をさらに 1.2 秒溜めると、次の居合 (ペット・キル) が周りの人を全員まとめて斬る
/// ・抜刀中・立ち合い中のサムライは、キルされても体力が 50 より多ければ倒れずに体力が 50 減る
/// ・守の道: インポスターを設定数斬って生き残り、クルーが勝てば一緒に勝つ
/// ・修羅の道: インポスター以外を設定数斬ると堕ちる。堕ちた後に生存者の設定割合を斬るか、
///   自分以外の生存者が 1 人以下(インポスターでない)になると単独勝利。堕ちている間はクルー・インポスターは人数では勝てない
/// </summary>
public sealed partial class Samurai : RoleBase, IKiller, IAdditionalWinner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Samurai),
            player => new Samurai(player),
            CustomRoles.Samurai,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 2700,
            SetupOptionItem,
            "サムライ",
            "#4a8cff",
            isDesyncImpostor: true
        );
    public Samurai(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        drawn = false;
        sheathedAt = Time.time;
        ki = KiMax;
        spentUntil = 0f;
        lastSwingAt = -10f;
        chain = 0;
        facing = Vector2.right;
        lastPos = Vector2.zero;
        impostorKills = otherKills = carnageKills = carnageGoal = 0;
        fallen = pathDone = false;
        Instances.Add(this);
        if (Instances.Count == 1)
        {
            CustomRoleManager.MarkOthers.Add(GetMarkOthers);
            CustomRoleManager.SuffixOthers.Add(GetSuffixOthers);
        }
    }
    public override void OnDestroy()
    {
        Instances.Remove(this);
        if (Instances.Count == 0)
        {
            CustomRoleManager.MarkOthers.Remove(GetMarkOthers);
            CustomRoleManager.SuffixOthers.Remove(GetSuffixOthers);
        }
    }

    private static OptionItem OptionPathKills;
    private static OptionItem OptionFallKills;
    private static OptionItem OptionCarnageShare;
    private static OptionItem OptionSlashRange;
    private static OptionItem OptionShowHpToAll;
    private static OptionItem OptionAnnounceFall;
    private static OptionItem OptionAnnounceSlot;
    private static OptionItem OptionCutRestore;
    private static OptionItem OptionCutRestoreTime;
    private static OptionItem OptionSheatheStill;
    enum OptionName
    {
        SamuraiPathKills,
        SamuraiFallKills,
        SamuraiCarnageShare,
        SamuraiSlashRange,
        SamuraiShowHpToAll,
        SamuraiAnnounceFall,
        SamuraiAnnounceSlot,
        SamuraiCutRestore,
        SamuraiCutRestoreTime,
        SamuraiSheatheStill,
    }

    private static void SetupOptionItem()
    {
        OptionPathKills = IntegerOptionItem.Create(RoleInfo, 10, OptionName.SamuraiPathKills, new(1, 3, 1), 1, false)
            .SetValueFormat(OptionFormat.Players);
        OptionFallKills = IntegerOptionItem.Create(RoleInfo, 11, OptionName.SamuraiFallKills, new(1, 5, 1), 2, false)
            .SetValueFormat(OptionFormat.Players);
        OptionCarnageShare = IntegerOptionItem.Create(RoleInfo, 12, OptionName.SamuraiCarnageShare, new(20, 50, 5), 35, false)
            .SetValueFormat(OptionFormat.Percent);
        OptionSlashRange = FloatOptionItem.Create(RoleInfo, 13, OptionName.SamuraiSlashRange, new(1f, 3.5f, 0.25f), 2f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionShowHpToAll = BooleanOptionItem.Create(RoleInfo, 14, OptionName.SamuraiShowHpToAll, false, false);
        OptionAnnounceFall = BooleanOptionItem.Create(RoleInfo, 15, OptionName.SamuraiAnnounceFall, false, false);
        OptionAnnounceSlot = BooleanOptionItem.Create(RoleInfo, 16, OptionName.SamuraiAnnounceSlot, true, false);
        OptionCutRestore = StringOptionItem.Create(RoleInfo, 17, OptionName.SamuraiCutRestore, CutRestoreTexts, (int)CutRestoreMode.Seconds, false);
        OptionCutRestoreTime = FloatOptionItem.Create(RoleInfo, 18, OptionName.SamuraiCutRestoreTime, new(5f, 120f, 5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSheatheStill = FloatOptionItem.Create(RoleInfo, 19, OptionName.SamuraiSheatheStill, new(0.5f, 5f, 0.5f), 2f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    /// <summary>斬った扉の戻り方</summary>
    private enum CutRestoreMode { Meeting, Seconds, Never }
    private static readonly string[] CutRestoreTexts = { "SamuraiCutRestoreMeeting", "SamuraiCutRestoreSeconds", "SamuraiCutRestoreNever" };

    /******** 数字 (MoreRolesPlus と同じ) ********/
    private const float KiMax = 100f;
    private const float StrokeCost = 18f, ChainCost = 10f, ChainGap = 0.8f;
    // 気の戻り (毎秒): MoreRolesPlus (34・16・12) より少し遅くした
    private const float RegenSheathed = 29f, RegenStill = 13.5f, RegenMoving = 10f;
    private const float SpentTime = 1.6f, SpentRefill = 25f;
    // 居合の溜め: 納刀して立ち止まっている秒数 (歩くと溜め直し)。溜め切りの一太刀はペットの居合だけ
    private const float ChargeTime = 3.0f, ChargeDelay = 0.12f, FullCharge = 0.93f;
    /// <summary>試合の始め・会議の後に刀を振れない秒数</summary>
    private const float ReadyDelay = 10f;
    /// <summary>
    /// ★テスト用 (あとで false に戻す): true の間は、必殺技が最初から何度でも使え、
    /// サムライがいる試合は人数では終わらない (インポスターとサムライだけになっても続く)
    /// </summary>
    internal const bool TestMode = false;
    /// <summary>テストモード中は、ホストを必ずサムライにする (役職を配る前に呼ぶ・設定でサムライが 0 人でも入る)</summary>
    public static void ReserveHostForTest()
    {
        if (!TestMode || !AmongUsClient.Instance.AmHost || PlayerControl.LocalPlayer == null) return;
        Modules.SelectRoles.Set(PlayerControl.LocalPlayer.PlayerId, CustomRoles.Samurai);
        Logger.Info("テストモード: ホストをサムライにする", "Samurai");
    }
    /// <summary>必殺技: 半径・キルボタン 2 回押しの間隔・斬るまでの間 (斬る人と斬られる人がその場で止まる)</summary>
    /// <summary>必殺技: 半径・溜め切った居合をさらに溜める秒数 (MoreRolesPlus と同じ。溜め切っただけでは必殺技にならないので、人混みで不意に撃たない)</summary>
    private const float UltRadius = 4f, UltChargeTime = 1.2f;
    private const int IaiCharged = 30;
    private const float BodyPad = 0.35f;
    private const float ArcHalf = 60f;     // 斬りの扇の半分の角度
    private const float Touching = 0.5f;   // これより近い人は向きによらず当たる
    private const int MaxHp = 100;
    private const int KilledDamage = 50;   // キルされた時に減る体力
    private const float LeaveDistance = 7f, LeaveSeconds = 4f;
    private const float SwingCooldown = 0.3f;
    /// <summary>踏み込み: 気の減り・進む距離・壁の手前で止まる余裕</summary>
    private const float DashCost = 26f, DashDistance = 2.5f, DashWallGap = 0.35f;
    /// <summary>扉は刀の届く距離より少し先まで斬れる (扉の厚みの分)</summary>
    private const float DoorReachSlack = 0.25f;

    private static readonly List<Samurai> Instances = new();
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【サムライ】");

    /******** 立ち合い (体力はホストが持つ。会議で全部畳む) ********/
    private static readonly Dictionary<byte, int> Hp = new();
    /// <summary>立ち合いの組 (2 人の ID の小さい方, 大きい方) → 最後に離れ始めた時刻 (離れていなければ -1)</summary>
    private static readonly Dictionary<(byte, byte), float> Duels = new();

    [GameModuleInitializer]
    public static void Init()
    {
        Hp.Clear();
        Duels.Clear();
        DuelStartedAt.Clear();
        CounterAt.Clear();
        ClearDuelExtras();
        announced = false;
        CutDoors.Clear();
    }
    /// <summary>この試合で「サムライがいる」を知らせたか</summary>
    private static bool announced;

    private static int HpOf(byte id) => Hp.TryGetValue(id, out var v) ? v : MaxHp;
    private static (byte, byte) Key(byte a, byte b) => a < b ? (a, b) : (b, a);
    private static bool InDuel(byte id) => Duels.Keys.Any(k => k.Item1 == id || k.Item2 == id);
    private static bool InDuelWith(byte a, byte b) => Duels.ContainsKey(Key(a, b));
    /// <summary>
    /// 立ち合いに入れる。始まった時は、二人とも体力を出す (本人と相手の画面だけ。MoreRolesPlus と同じ)。
    /// 相手には反撃のしかた (キルで反撃) を知らせる (Zero オリジナル)
    /// </summary>
    private static void JoinDuel(byte a, byte b)
    {
        var started = !Duels.ContainsKey(Key(a, b));
        Duels[Key(a, b)] = -1f;
        if (!started) return;
        Hp.TryAdd(a, MaxHp);
        Hp.TryAdd(b, MaxHp);
        foreach (var id in new[] { a, b })
        {
            var pc = Utils.GetPlayerById(id);
            if (pc == null) continue;
            if (pc.GetRoleClass() is not Samurai) DuelStartedAt[id] = Time.time;
            Utils.NotifyRoles(SpecifySeer: pc);
        }
        OnDuelStarted(a, b);
    }
    /// <summary>サムライと立ち合いを始めた時刻 (相手の側。知らせを大きく出す間)</summary>
    private static readonly Dictionary<byte, float> DuelStartedAt = new();
    /// <summary>最後にペットで反撃した時刻</summary>
    private static readonly Dictionary<byte, float> CounterAt = new();
    /// <summary>ペットの反撃: 減る体力・続けて撫でられる間隔・届く距離</summary>
    private const int CounterDamage = 20;
    private const float CounterCooldown = 1.0f, CounterReach = 2.0f;
    private const float CounterNoticeTime = 4f;

    /// <summary>立ち合いの組を見直す: 片方が死んだ・離れたまま時間が経った組は畳み、組の無くなった人は体力が戻る</summary>
    private static void TickDuels()
    {
        if (Duels.Count == 0) { DuelStartedAt.Clear(); return; }
        var now = Time.time;
        var ended = new List<(byte, byte)>();
        foreach (var key in Duels.Keys.ToArray())
        {
            var a = Utils.GetPlayerById(key.Item1);
            var b = Utils.GetPlayerById(key.Item2);
            if (a == null || b == null || !a.IsAlive() || !b.IsAlive()) { Duels.Remove(key); ended.Add(key); continue; }
            var far = Vector2.Distance(a.GetTruePosition(), b.GetTruePosition()) > LeaveDistance;
            if (!far) Duels[key] = -1f;
            else if (Duels[key] < 0f) Duels[key] = now;
            else if (now - Duels[key] >= LeaveSeconds) { Duels.Remove(key); ended.Add(key); }
        }
        foreach (var key in ended) OnDuelEnded(key);
        // 大きな知らせは CounterNoticeTime 秒だけ (過ぎたら小さくする)
        foreach (var (id, at) in DuelStartedAt.ToArray())
        {
            var expired = now - at >= CounterNoticeTime;
            if (InDuel(id) && !expired) continue;
            DuelStartedAt.Remove(id);
            if (expired) { var pc = Utils.GetPlayerById(id); if (pc != null) Utils.NotifyRoles(SpecifySeer: pc); }
        }
        foreach (var id in Hp.Keys.ToArray())
        {
            if (InDuel(id)) continue;
            Hp.Remove(id);
            var pc = Utils.GetPlayerById(id);
            if (pc != null) Utils.NotifyRoles(SpecifySeer: pc);
        }
    }

    /******** この人の状態 ********/
    private bool drawn;
    private float sheathedAt;
    /// <summary>この時刻まで刀を振れない (0 = 試合が始まってまだ決めていない)</summary>
    private float readyAt;
    private float ki;
    private float spentUntil;
    private float lastSwingAt;
    private int chain;
    private Vector2 facing;
    private Vector2 lastPos;
    private float lastPosAt;
    /// <summary>直前に見た時に歩いていたか (0.1 秒ごとに見直す)</summary>
    private bool movingNow;
    /// <summary>最後に歩いた・振った・抜いた時刻 (抜刀中にこれから設定秒数たつと自動で納刀)</summary>
    private float lastActiveAt;
    private int shownKiStep = -1;
    private int impostorKills, otherKills, carnageKills, carnageGoal;
    private bool fallen, pathDone;
    private bool ultUsed, ultRunning;

    /// <summary>必殺技: 道を決めた (守の道を極めた・修羅に堕ちた) 後、1 試合に 1 回</summary>
    private bool UltReady => TestMode || ((pathDone || fallen) && !ultUsed);
    /// <summary>納刀して立ち止まっている秒数 (居合の溜め)</summary>
    private float ChargeSeconds => drawn ? 0f : Time.time - sheathedAt - ChargeDelay;
    /// <summary>必殺技の溜めができている (溜め切ってから、さらに UltChargeTime 溜めた)。次の居合が必殺技になる</summary>
    private bool UltCharged => UltReady && !ultRunning && ChargeSeconds >= ChargeTime + UltChargeTime;

    private bool Spent => Time.time < spentUntil;
    private bool Ready => readyAt > 0f && Time.time >= readyAt;
    private float SlashReach => OptionSlashRange.GetFloat() + BodyPad;

    /******** ボタン ********/
    // キルボタン: その人の向きへ斬る (キルはしない)
    // ガードは倒す一撃の時だけ Hit で確かめるので、キルボタンの段階では確かめない
    public bool IsKiller => false;
    public bool CanUseKillButton() => Player.IsAlive();
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => readyAt <= 0f ? ReadyDelay : Mathf.Max(SwingCooldown, readyAt - Time.time);
    public bool OverrideKillButtonText(out string text)
    {
        text = drawn ? "斬る" : "居合";
        return true;
    }
    // ファントムのボタンの文字 (本編の役職の名前から引くと、ホストの画面で「INVALID」になる)
    public override string GetAbilityButtonText() => drawn ? "踏み込み" : "抜刀";
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        info.DoKill = false;
        if (info.IsSuicide) return;
        if (TryBindPress()) return; // 鍔迫り合いの連打
        var target = info.AttemptTarget;
        SwingAt(target);
    }
    private void SwingAt(PlayerControl target)
    {
        var dir = target.GetTruePosition() - Player.GetTruePosition();
        Swing(dir.sqrMagnitude > 0.0001f ? dir.normalized : facing, target.PlayerId, false);
    }

    /******** 必殺技 ********/
    /// <summary>
    /// 半径 UltRadius の (壁越しでない) 人を全員まとめて斬る。範囲に誰もいなければ撃たない (回数も減らない)。
    /// 演出 (名前を巨大な文字に置き換える・波動砲と同じやり方。WaveCannonBeam.TryGetName から呼ばれる):
    /// MoreRolesPlus の必殺技 (白い画面に墨の円 → 斬撃のカットイン → 赤い画面 → 血しぶきの帯 → 画面のひび) に寄せている
    ///   構え (0〜0.5 秒): サムライの頭上に「一閃」・斬られる人の名前が赤い「斬」・斬られる人に赤い画面
    ///   円相 (0.5〜0.9 秒): 白い光の中に黒い墨の円
    ///   斬撃 (0.9〜2.0 秒): 巨大な ＼ → ／ → 乂(十文字斬り) → ※(火花)
    ///   2.0 秒: 全員倒れる (赤い画面)。横一文字の血しぶきの帯 (3.2 秒まで)
    ///   ひび (3.2〜4.4 秒): 画面に白いひびが走る。4.4 秒で名前が戻る
    /// 斬る人は帯が消えるまで、斬られる人は斬られるまで、その場で止まる
    /// 動き (MoreRolesPlus と同じく): 構えで一番近い相手の目の前に詰め、三太刀で相手のまわりを飛び回り、
    /// 斬った瞬間に相手を突き抜けて反対側に抜ける (どれも壁の向こうには行かない)
    /// </summary>
    private bool TryUlt()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !GameStates.IsInTask || !UltReady || ultRunning) return false;
        var me = Player.GetTruePosition();
        var victims = Main.AllAlivePlayerControls.Where(t =>
            t != null && t.PlayerId != Player.PlayerId && !CustomNetObject.Is(t) && !t.inVent && !t.inMovingPlat && !t.onLadder
            && Vector2.Distance(me, t.GetTruePosition()) <= UltRadius
            && !PhysicsHelpers.AnythingBetween(me, t.GetTruePosition(), Constants.ShipAndObjectsMask, false)).ToList();
        if (victims.Count == 0) return false;
        ultUsed = true;
        ultRunning = true;
        ultStage = UltStage.Stance;
        strokeTarget = byte.MaxValue;
        ultVictims.Clear();
        ultVictims.UnionWith(victims.Select(v => v.PlayerId));
        Logger.Info($"{Player.GetNameWithRole()} : 必殺技 (当たり {victims.Count}人: {string.Join(", ", victims.Select(v => v.GetNameWithRole()))})", nameof(Samurai));
        // 斬る人と斬られる人は、斬るまでその場で止まる
        var frozen = new List<PlayerControl>(victims) { Player };
        var speeds = frozen.ToDictionary(p => p.PlayerId, p => Main.AllPlayerSpeed.TryGetValue(p.PlayerId, out var v) ? v : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod));
        foreach (var p in frozen)
        {
            Main.AllPlayerSpeed[p.PlayerId] = Main.MinSpeed;
            p.MarkDirtySettings();
        }
        foreach (var v in victims) v.KillFlash(); // 斬られる人に「来る」と分からせる

        // 動き: 一番近い相手の目の前に詰める
        victims.Sort((a, c) => Vector2.Distance(me, a.GetTruePosition()).CompareTo(Vector2.Distance(me, c.GetTruePosition())));
        var center = victims.Aggregate(Vector2.zero, (acc, v) => acc + v.GetTruePosition()) / victims.Count;
        var line = center - me;
        line = line.sqrMagnitude > 0.0001f ? line.normalized : (facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right);
        var first = victims[0].GetTruePosition();
        var closeIn = Vector2.Distance(me, first) - 0.6f;
        if (closeIn > 0.3f) UltMove(me + (first - me).normalized * Reach(me, (first - me).normalized, closeIn));
        Utils.NotifyRoles(ForceLoop: true);

        var restored = false;
        void Restore()
        {
            if (restored) return;
            restored = true;
            foreach (var p in frozen)
            {
                if (p == null) continue;
                Main.AllPlayerSpeed[p.PlayerId] = speeds[p.PlayerId];
                p.MarkDirtySettings();
            }
        }
        void Stage(UltStage stage, float at)
            => _ = new LateTask(() =>
            {
                if (!ultRunning || !GameStates.IsInTask) return;
                ultStage = stage;
                // 三太刀: 相手のまわりを飛び回る (一太刀ごとに次の相手の横へ。一人なら左右・上と入れ替わる)
                var n = stage switch { UltStage.Stroke1 => 0, UltStage.Stroke2 => 1, UltStage.Stroke3 => 2, _ => -1 };
                if (n >= 0 && Player.IsAlive())
                {
                    var v = victims[n % victims.Count];
                    if (v != null && v.IsAlive())
                    {
                        strokeTarget = v.PlayerId;
                        var vp = v.GetTruePosition();
                        var side = n switch { 0 => new Vector2(-line.y, line.x), 1 => new Vector2(line.y, -line.x), _ => -line };
                        UltMove(vp + side * Reach(vp, side, UltHop));
                    }
                }
                Utils.NotifyRoles(ForceLoop: true);
            }, at, "Samurai.UltStage");
        Stage(UltStage.Enso, 0.5f);
        Stage(UltStage.Stroke1, 0.9f);
        Stage(UltStage.Stroke2, 1.15f);
        Stage(UltStage.Stroke3, 1.4f);
        Stage(UltStage.Burst, 1.7f);
        Stage(UltStage.Crack, UltBandUntil);
        // 斬る
        _ = new LateTask(() =>
        {
            if (!ultRunning || !GameStates.IsInTask || !Player.IsAlive()) { EndUlt(); return; }
            SetDrawn(true);
            ultStage = UltStage.Band;
            // 斬った瞬間に、一番遠い相手を突き抜けて反対側に抜ける
            var last = victims[^1].GetTruePosition();
            UltMove(last + line * Reach(last, line, UltPassThrough));
            var counted = false;
            foreach (var t in victims)
            {
                if (t == null || !t.IsAlive()) continue;
                counted |= Hit(t, MaxHp);
            }
            if (counted) UpdatePath();
            Player.KillFlash();
            Utils.NotifyRoles(ForceLoop: true);
        }, UltKillAt, "Samurai.Ult");
        // 帯が消えたら動けるようにする (会議になっていても必ず戻す)
        _ = new LateTask(Restore, UltBandUntil, "Samurai.UltRestore");
        // 名前を戻す (会議になっていても必ず戻す)
        _ = new LateTask(() =>
        {
            Restore();
            EndUlt();
        }, UltEndAt, "Samurai.UltEnd");
        return true;
    }
    /// <summary>from から dir へ、壁に当たらずに行ける距離 (max まで・0.25 刻み。踏み込みと同じ)</summary>
    private static float Reach(Vector2 from, Vector2 dir, float max)
    {
        var go = 0f;
        for (var d = 0.25f; d <= max + 0.001f; d += 0.25f)
        {
            if (PhysicsHelpers.AnyNonTriggersBetween(from, dir, d + DashWallGap, Constants.ShipAndObjectsMask)) break;
            // 線の上に壁がなくても、着いた所で体が壁に重なると、そこから壁をすり抜けて歩けてしまう
            if (OverlapsWall(from + dir * d)) continue;
            go = d;
        }
        return go;
    }
    /// <summary>足元 (GetTruePosition) を pos に置いた時、体 (半径 BodyRadius) が壁や物に重なるか</summary>
    private static bool OverlapsWall(Vector2 pos)
    {
        foreach (var col in Physics2D.OverlapCircleAll(pos, BodyRadius, Constants.ShipAndObjectsMask))
            if (col != null && !col.isTrigger) return true;
        return false;
    }
    private const float BodyRadius = 0.3f;
    /// <summary>必殺技の動き: 足元 (GetTruePosition) を truePos に合わせて瞬間移動する</summary>
    private void UltMove(Vector2 truePos)
    {
        if (!Player.IsAlive() || Player.inVent) return;
        var offset = (Vector2)Player.transform.position - Player.GetTruePosition();
        Warp(Player, truePos + offset);
    }
    private void EndUlt()
    {
        if (!ultRunning) return;
        ultRunning = false;
        ultVictims.Clear();
        if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true);
    }

    private enum UltStage { Stance, Enso, Stroke1, Stroke2, Stroke3, Burst, Band, Crack }
    private UltStage ultStage;
    private readonly HashSet<byte> ultVictims = new();
    private const float UltKillAt = 2.0f, UltBandUntil = 3.2f, UltEndAt = 4.4f;
    /// <summary>斬った後に相手を突き抜けて進む距離</summary>
    private const float UltPassThrough = 4f;
    /// <summary>三太刀で相手のまわりを飛ぶ時の、相手からの距離</summary>
    private const float UltHop = 1.3f;
    /// <summary>今の一太刀で斬っている相手 (この人の体に斬撃の文字を出す。サムライの姿が隠れないように)</summary>
    private byte strokeTarget = byte.MaxValue;

    /// <summary>必殺技の最中のサムライがいるか (名前を全員分送り直す)</summary>
    public static bool UltActive => Instances.Any(s => s.ultRunning);

    /// <summary>キルボタンのダブルタップ(必殺技)を、連打キルのガードで止めないようにする</summary>
    public static bool IgnoreRapidKillGuard(PlayerControl killer)
        => killer != null && Instances.Any(s => s.Player != null && s.Player.PlayerId == killer.PlayerId);

    /// <summary>必殺技の演出: seer の画面での target の名前を置き換えるか (WaveCannonBeam.TryGetName から呼ぶ)</summary>
    public static bool TryGetUltName(PlayerControl seer, PlayerControl target, out string name)
    {
        name = null;
        foreach (var s in Instances)
        {
            if (!s.ultRunning || s.Player == null) continue;
            if (target.PlayerId == s.Player.PlayerId) { name = s.UltName(); return true; }
            if (s.ultVictims.Contains(target.PlayerId) && target.IsAlive())
            {
                // 今斬られている人の体に斬撃。ほかは赤い「斬」
                name = target.PlayerId == s.strokeTarget ? s.StrokeName() : "<size=300%><color=#ff3b3b>斬</color></size>";
                if (name == null) name = "<size=300%><color=#ff3b3b>斬</color></size>";
                return true;
            }
        }
        // 立ち合いの入りの幕・外の人の画面での影 (Samurai.Duel.cs)
        return TryGetDuelName(seer, target, out name);
    }
    // 名前の文字の組み立て。ゲームそのままの画面 (ゲスト) では名前の 2 行目より下が切れるので、
    // 重ねる絵も全部 1 行の中で作る (<space> で戻って上から描き、<voffset> で高さをそろえる)
    private const string Gold = "#ffd84d", Blade = "#dff1ff";
    private static string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>体に重なる高さに下ろした 1 行 (行の高さを、一番大きい文字の 0.86 倍にする。波動砲のビームと同じやり方)</summary>
    private static string Row(int size, string body) => $"<line-height={size * 86 / 100}%>\n{body}</line-height>";
    /// <summary>文字の大きさ size・色 color の絵 (全角 1 文字の幅 = 1em)</summary>
    private static string Seg(int size, string color, string text) => $"<size={size}%><color={color}>{text}</color></size>";
    /// <summary>
    /// 前の絵 (大きさ baseSize・幅 baseEm 文字) の真ん中に、大きさ size・幅 em 文字の絵を重ねる。
    /// 戻って描いて、前の絵の右端まで進めておくので、行全体の幅 (真ん中寄せ) は変わらない
    /// </summary>
    private static string OverSeg(int baseSize, float baseEm, int size, float em, string color, string text)
    {
        var baseW = baseSize * baseEm; // 幅を「大きさ% × 文字数」で測る
        var w = size * em;
        var back = (baseW + w) / 2f / size;  // 右端から、重ねる絵の左端まで戻る
        var fwd = (baseW - w) / 2f / size;   // 描いた後、前の絵の右端まで進む
        var voff = (baseSize - size) * 0.38f / size; // 真ん中の高さをそろえる
        return $"<size={size}%><space=-{F(back)}em><voffset={F(voff)}em><color={color}>{text}</color></voffset><space={F(fwd)}em></size>";
    }

    /// <summary>サムライの体の上の絵</summary>
    private string UltName() => ultStage switch
    {
        UltStage.Stance => $"<line-height=900%>\n<size=700%><color={Gold}>一閃</color></size></line-height>",
        // 白い光の中に黒い墨の円 (円相)
        UltStage.Enso => Row(6000, Seg(6000, "#ffffff", "███") + OverSeg(6000, 3, 3000, 1, "#111111", "◯")),
        // 三太刀の間は、斬撃は斬られる人の体に出す。サムライは姿が見えるように、頭の上に小さく「一閃」だけ
        UltStage.Stroke1 or UltStage.Stroke2 or UltStage.Stroke3 => $"<size=250%><color={Gold}>一閃</color></size>",
        // 斬った瞬間の火花
        UltStage.Burst => Row(3000, Seg(3000, "#ffffff", "※") + OverSeg(3000, 1, 1800, 1, "#ff9be6", "╳")),
        // 横一文字の血しぶき: 赤い太い帯の真ん中に、薄い桃色と白の線 (少し透かして、サムライの姿が見えるように)
        UltStage.Band => Row(5000, Seg(5000, "#d10000c0", "━━━━━━━━━━━━")
            + OverSeg(5000, 12, 2600, 23, "#ffc4c4c0", "━━━━━━━━━━━━━━━━━━━━━━━")
            + OverSeg(5000, 12, 1200, 50, "#ffffffd0", "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━")),
        // 画面のひび (上下 2 段を 1 行の中で重ねる)
        _ => Row(2800, $"<size=2800%><color=#ffffffcc><voffset=0.45em>╲　╱╳</voffset><space=-4em><voffset=-0.45em>╳╱　╲</voffset></color></size>"),
    };

    /// <summary>今斬られている人の体の上の斬撃 (＼ → ／ → 乂)</summary>
    private string StrokeName() => ultStage switch
    {
        UltStage.Stroke1 => Row(2500, Seg(2500, Blade, "＼")),
        UltStage.Stroke2 => Row(2500, Seg(2500, Blade, "／")),
        UltStage.Stroke3 => Row(2500, Seg(2500, RoleInfo.RoleColorCode, "乂")),
        _ => null,
    };

    // ペット: 向いている方を斬る (人がいなくても振れる)
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => 0f;
    public override void OnPet() => Swing(facing, byte.MaxValue, true);

    // ファントム (透明にはならない): 抜刀中は踏み込み、納刀中は斬らずに抜く (MoreRolesPlus と同じく、踏み込みは抜いている時だけ)。
    // 納刀は、抜刀中に設定秒数立ち止まる (歩かず振らず) と自動でする
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = CalculateKillCooldown();
        if (drawn) Dash();
        else if (Ready && !Spent && Player.IsAlive() && GameStates.IsInTask) SetDrawn(true);
        return false;
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = 1f;
        opt.SetVision(false);
    }

    private void SetDrawn(bool on)
    {
        if (drawn == on) return;
        drawn = on;
        if (!on) sheathedAt = Time.time;
        else lastActiveAt = Time.time;
        Logger.Info($"{Player.GetNameWithRole()} : {(on ? "抜刀" : "納刀")}", nameof(Samurai));
        Utils.NotifyRoles();
    }

    /******** 斬る ********/
    /// <summary>dir の向きの扇を斬る。aimed = キルボタンで狙った人 (扇の外でも当てる)。byPet = ペットで振った</summary>
    private void Swing(Vector2 dir, byte aimed, bool byPet)
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !GameStates.IsInTask) return;
        if (Spent || !Ready) return;
        if (bind != null && (bind.A == this || bind.B == this)) return; // 鍔迫り合いの最中はキルボタンの連打だけ
        var now = Time.time;
        var iai = !drawn;
        // 居合の溜め = 納刀して立ち止まっている秒数 (歩くと溜め直し)
        var charge = iai ? Mathf.Clamp01((now - sheathedAt - ChargeDelay) / ChargeTime) : 0f;
        // 続けて振ると気の減りが少なく、強くなる (居合は続けても安くしない)
        var chained = !iai && now - lastSwingAt <= ChainGap;
        chain = chained ? chain + 1 : 0;
        lastSwingAt = now;
        UseKi(chained ? ChainCost : StrokeCost);
        // 必殺技の溜めができていれば、この居合が必殺技 (範囲に誰もいなければ普通の居合のまま・回数も減らない)
        if (iai && UltCharged && TryUlt()) return;
        if (iai) SetDrawn(true);
        // 別のサムライの斬りが届きかけている所へ斬り返したら、弾き合い (どちらにも当たらない)
        if (TryClash(dir)) return;
        SwingSound();

        var damage = iai ? 20 + (int)(IaiCharged * charge) : chain switch { 0 => 20, 1 => 30, _ => 40 };
        // 溜め切りの一太刀は、向きを自分で合わせるペットの居合だけ (キルボタンは相手に自動で向くので一太刀にしない)
        var full = byPet && iai && charge >= FullCharge;
        var me = Player.GetTruePosition();
        var hits = new List<PlayerControl>();
        foreach (var target in Main.AllAlivePlayerControls)
        {
            if (target == null || target.PlayerId == Player.PlayerId || CustomNetObject.Is(target)) continue;
            if (target.inVent || target.inMovingPlat || target.onLadder) continue;
            var to = target.GetTruePosition() - me;
            var dist = to.magnitude;
            if (dist > SlashReach) continue;
            var inArc = dist <= Touching || target.PlayerId == aimed || Vector2.Angle(dir, to) <= ArcHalf;
            if (!inArc) continue;
            if (PhysicsHelpers.AnythingBetween(me, target.GetTruePosition(), Constants.ShipAndObjectsMask, false)) continue;
            hits.Add(target);
        }
        Logger.Info($"{Player.GetNameWithRole()} : {(iai ? $"居合(溜め{charge:0.00})" : $"斬り(連撃{chain})")} 威力{damage} 当たり{hits.Count}人", nameof(Samurai));
        var counted = false;
        foreach (var target in hits)
        {
            // 溜め切りの居合は、立ち合いの外からの不意打ちなら誰でも、戦えない人なら立ち合いの中でも一太刀
            var dmg = full && (!InDuelWith(Player.PlayerId, target.PlayerId) || !IsFighter(target)) ? MaxHp : damage;
            counted |= Strike(target, dmg, target.GetTruePosition() - me);
        }
        if (counted) UpdatePath();
        CutDoorsInArc(me, dir);
        // 溜めた居合 (2 段以上) の後は、斬った向きへ駆け抜ける
        if (iai && charge >= DashThroughCharge) SnapBy(Player, dir, DashThroughDistance);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /******** 踏み込み ********/
    /// <summary>向いている方へ DashDistance 進む (壁の手前で止まる)。気を DashCost 使う</summary>
    private void Dash()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || !GameStates.IsInTask || Spent || !drawn) return;
        if (Player.inVent || Player.inMovingPlat || Player.onLadder) return;
        var from = Player.GetTruePosition();
        var dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        // 0.25 ずつ先を見て、壁に当たらず・体が壁に重ならない所まで
        var go = Reach(from, dir, DashDistance);
        if (go < 0.5f) return; // 目の前が壁
        UseKi(DashCost);
        lastActiveAt = Time.time;
        Warp(Player, (Vector2)Player.transform.position + dir * go);
        Logger.Info($"{Player.GetNameWithRole()} : 踏み込み {go:0.00}", nameof(Samurai));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /******** 扉を斬る ********/
    /// <summary>斬った扉 (ShipStatus.AllDoors の番号) → 戻る時刻 (戻らないなら +∞)。斬った扉は開いたまま閉まらない</summary>
    private static readonly Dictionary<int, float> CutDoors = new();

    /// <summary>一振りの扇の中の扉を斬る (人がいなくても)</summary>
    private void CutDoorsInArc(Vector2 me, Vector2 dir)
    {
        var ship = ShipStatus.Instance;
        if (ship == null || ship.AllDoors == null) return;
        var reach = SlashReach + DoorReachSlack;
        var mode = (CutRestoreMode)OptionCutRestore.GetValue();
        var until = mode == CutRestoreMode.Seconds ? Time.time + OptionCutRestoreTime.GetFloat() : float.PositiveInfinity;
        var cut = 0;
        for (var i = 0; i < ship.AllDoors.Count; i++)
        {
            var door = ship.AllDoors[i];
            if (door == null) continue;
            // エアシップのラウンジのトイレ・ポーラスの除染室の扉は斬れない (扉の仕組みが違う)
            if (door.Room is SystemTypes.Lounge or SystemTypes.Decontamination) continue;
            Vector2 at = door.transform.position;
            var to = at - me;
            if (to.magnitude > reach) continue;
            if (to.magnitude > Touching && Vector2.Angle(dir, to) > ArcHalf) continue;
            // 扉の手前までに壁があれば斬れない (扉そのものに当たらないよう、手前 7 割まで見る)
            if (PhysicsHelpers.AnythingBetween(me, me + to * 0.7f, Constants.ShipOnlyMask, false)) continue;
            CutDoors[i] = until;
            OpenDoor(door);
            cut++;
        }
        if (cut == 0) return;
        Logger.Info($"{Player.GetNameWithRole()} : 扉を {cut} 枚斬った", nameof(Samurai));
    }

    /// <summary>扉を開けて全員に送る (スケルドは AutoDoorsSystemType・ほかのマップは DoorsSystemType)</summary>
    private static void OpenDoor(OpenableDoor door)
    {
        if (ShipStatus.Instance == null || !ShipStatus.Instance.Systems.TryGetValue(SystemTypes.Doors, out var system)) return;
        var auto = system.TryCast<AutoDoorsSystemType>();
        var autoDoor = door.TryCast<AutoOpenDoor>();
        if (auto != null && autoDoor != null) { auto.SetDoor(autoDoor, true); return; }
        door.SetDoorway(true);
        var doors = system.TryCast<DoorsSystemType>();
        if (doors != null) doors.IsDirty = true;
    }

    /// <summary>斬った扉が閉められていたら開け直す (扉のサボ・扉の戻し)。戻る時刻を過ぎた扉は普通に戻す</summary>
    private static void TickDoors()
    {
        if (CutDoors.Count == 0 || ShipStatus.Instance == null) return;
        var doors = ShipStatus.Instance.AllDoors;
        var now = Time.time;
        foreach (var i in CutDoors.Keys.ToArray())
        {
            if (i < 0 || i >= doors.Count || doors[i] == null || now >= CutDoors[i]) { CutDoors.Remove(i); continue; }
            if (!doors[i].IsOpen) OpenDoor(doors[i]);
        }
    }

    /// <summary>
    /// 倒れない一撃の「カキン」(盾の演出)。サムライの画面では相手に、斬られた人の画面では自分に出す。
    /// ただし盾の演出を受けるとその人のキルのクールが最初からになるので、キルボタンを持つ人の画面には出さない (名前の下の体力で分かる)
    /// </summary>
    private void Clang(PlayerControl target)
    {
        Player.RpcProtectedMurderPlayer(target);
        if (!HasKillTimer(target)) target.RpcProtectedMurderPlayer(target);
    }
    private static bool HasKillTimer(PlayerControl pc)
        => IsArmed(pc) || pc.GetCustomRole().IsImpostor() || (pc.GetRoleClass() is IKiller k && k.CanUseKillButton());

    /// <summary>刀を受けて戦える人 (インポスター・キルできる人・サムライ)</summary>
    private static bool IsFighter(PlayerControl pc)
        => pc.GetCustomRole().IsImpostor() || pc.GetRoleClass() is Samurai || (pc.GetRoleClass() is IKiller k && k.CanUseKillButton());

    /// <summary>体力を減らす。倒したら斬った数を数えて true</summary>
    private bool Hit(PlayerControl target, int damage)
    {
        var left = HpOf(target.PlayerId) - damage;
        if (left > 0)
        {
            JoinDuel(Player.PlayerId, target.PlayerId);
            Hp[target.PlayerId] = left;
            Clang(target);
            Utils.NotifyRoles(SpecifySeer: target);
            return false;
        }
        // 倒す一撃だけ、ガード (ガーディング・メディックなど) を確かめる。止められたら体力 1 で残す
        var info = new MurderInfo(Player, target, Player, target);
        if (!CustomRoleManager.RunGuards(info, target.GetRoleClass()) || !info.CanKill || !info.DoKill)
        {
            JoinDuel(Player.PlayerId, target.PlayerId);
            Hp[target.PlayerId] = 1;
            Logger.Info($"{Player.GetNameWithRole()} の斬りが {target.GetNameWithRole()} のガードに止められた", nameof(Samurai));
            Utils.NotifyRoles(SpecifySeer: target);
            return false;
        }
        Hp.Remove(target.PlayerId);
        var impostor = target.GetCustomRole().IsImpostor();
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        state.DeathReason = CustomDeathReason.Kill;
        // 倒した人が相手の所へ移らないように、斬られた人が自分で倒れる形にする。
        // ただし、キルされた時の能力 (ベイト・トラッパーなど) にはサムライが斬ったと伝える (自殺に見えないように)
        target.SetRealKiller(Player);
        CustomRoleManager.CheckMurderInfos[target.PlayerId] = new MurderInfo(Player, target, target, target);
        target.RpcMurderPlayer(target);
        Logger.Info($"{Player.GetNameWithRole()} が {target.GetNameWithRole()} を斬った", nameof(Samurai));
        if (impostor) impostorKills++;
        else otherKills++;
        if (fallen) carnageKills++;
        return true;
    }

    /******** ペットで反撃 (Zero オリジナル・今はインポスターにできないホストだけ) ********/
    /// <summary>サムライと立ち合っている (サムライではない) 人なら、そのサムライ。いなければ null</summary>
    private static Samurai DuelFoe(PlayerControl pc)
    {
        if (pc == null || !pc.IsAlive() || pc.GetRoleClass() is Samurai) return null;
        var me = pc.GetTruePosition();
        return Instances
            .Where(s => s.Player != null && s.Player.IsAlive() && InDuelWith(s.Player.PlayerId, pc.PlayerId))
            .OrderBy(s => Vector2.Distance(me, s.Player.GetTruePosition()))
            .FirstOrDefault();
    }
    /// <summary>ペットを撫でたら反撃にする人か (PetAbility: 撫でたまま動けなくならないように、すぐ撫でるのをやめさせる)</summary>
    public static bool CanCounterByPet(PlayerControl pc) => DuelFoe(pc) != null;

    /// <summary>
    /// PetAbility.OnPet から: サムライと立ち合っている人がペットを撫でたら、近くのサムライに反撃する。
    /// 反撃にした (この撫でを使った) なら true
    /// </summary>
    public static bool TryCounterByPet(PlayerControl pc)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return false;
        var foe = DuelFoe(pc);
        if (foe == null) return false;
        // キルボタンを持つ人 (立ち合いの間だけインポスターにした人も) はキルボタンで打てるので、ペットは回避 (MoreRolesPlus と同じ)。
        // インポスターにできないホストだけは、キルボタンが無ければペットで反撃
        if (HasKillTimer(pc)) { Dodge(pc, foe); return true; }
        var now = Time.time;
        if (CounterAt.TryGetValue(pc.PlayerId, out var last) && now - last < CounterCooldown) return true;
        var from = pc.GetTruePosition();
        var to = foe.Player.GetTruePosition();
        if (foe.ultRunning || Vector2.Distance(from, to) > CounterReach + BodyPad
            || PhysicsHelpers.AnythingBetween(from, to, Constants.ShipAndObjectsMask, false)) return true; // 届かない
        CounterAt[pc.PlayerId] = now;
        foe.TakeCounter(pc);
        return true;
    }

    /// <summary>ペットの反撃を受ける。体力が尽きたら倒れる</summary>
    private void TakeCounter(PlayerControl by)
    {
        var left = HpOf(Player.PlayerId) - CounterDamage;
        JoinDuel(by.PlayerId, Player.PlayerId);
        DuelStartedAt.Remove(by.PlayerId); // 反撃できたので、大きな知らせはもういらない
        if (left > 0)
        {
            Hp[Player.PlayerId] = left;
            by.RpcProtectedMurderPlayer(Player); // 撫でた人の画面で、刀で受けた音と光
            Logger.Info($"{Player.GetNameWithRole()} : {by.GetNameWithRole()} の反撃を受けた (体力 {left})", nameof(Samurai));
            Utils.NotifyRoles(SpecifySeer: Player);
            Utils.NotifyRoles(SpecifySeer: by);
            return;
        }
        Hp.Remove(Player.PlayerId);
        var state = PlayerState.GetByPlayerId(Player.PlayerId);
        state.DeathReason = CustomDeathReason.Kill;
        Player.SetRealKiller(by);
        CustomRoleManager.CheckMurderInfos[Player.PlayerId] = new MurderInfo(by, Player, Player, Player);
        Player.RpcMurderPlayer(Player);
        Logger.Info($"{by.GetNameWithRole()} が反撃で {Player.GetNameWithRole()} を倒した", nameof(Samurai));
        Utils.NotifyRoles(SpecifySeer: by);
    }

    /******** 気 ********/
    private void UseKi(float cost)
    {
        ki -= cost;
        if (ki >= 0f) return;
        // 尽きた: 刀が下がって少しの間振れない
        ki = 0f;
        spentUntil = Time.time + SpentTime;
        Player.SetKillCooldown(SpentTime);
        Logger.Info($"{Player.GetNameWithRole()} : 気が尽きた", nameof(Samurai));
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        var now = Time.time;
        // 立ち合いの見直しは、いるサムライの 1 人目だけが 0.25 秒ごとにする (死んでいてもする)。
        // 1 人目が抜けた (PlayerControl が無い) 時は次の人がする (見直しが止まって名前が「？？？」のまま残らないように)
        if (Instances.FirstOrDefault(s => s.Player != null) == this && (int)(now * 4) != (int)((now - Time.fixedDeltaTime) * 4)) { TickDuels(); TickDoors(); }
        if (!Player.IsAlive()) return;
        if (readyAt <= 0f)
        {
            readyAt = now + ReadyDelay;
            sheathedAt = now;
            Player.SetKillCooldown(ReadyDelay);
            // 試合の始めに、サムライがいることを全員に知らせる (誰かは言わない・MoreRolesPlus と同じ)
            if (!announced && OptionAnnounceSlot.GetBool())
            {
                announced = true;
                Utils.SendMessageAutoSplit("この試合にはサムライがいる。抜いた刀(刃)に気をつけろ。", true, Title);
            }
        }
        // 向き = 直前に歩いた向き (立ち止まっていれば最後に歩いた向き)
        if (now - lastPosAt >= 0.1f)
        {
            var pos = Player.GetTruePosition();
            var d = pos - lastPos;
            movingNow = lastPosAt > 0f && d.sqrMagnitude > 0.0025f && d.sqrMagnitude < 4f;
            if (movingNow)
            {
                facing = d.normalized;
                lastActiveAt = now;
                if (!drawn) sheathedAt = now; // 歩くと居合の溜めは始めから
            }
            lastPos = pos;
            lastPosAt = now;
        }
        var moving = movingNow;
        // 抜刀中に設定秒数立ち止まったら (歩かず振らず)、自動で納刀
        if (drawn && !ultRunning && now - Mathf.Max(lastActiveAt, lastSwingAt) >= OptionSheatheStill.GetFloat()) SetDrawn(false);
        // 気が溜まる (納めている間に速く・抜いて止まっている間はゆっくり・歩いている間はさらにゆっくり)
        if (Spent) { }
        else if (spentUntil > 0f && ki <= 0f) { ki = SpentRefill; spentUntil = 0f; }
        else ki = Mathf.Min(KiMax, ki + Time.fixedDeltaTime * (!drawn ? RegenSheathed : moving ? RegenMoving : RegenStill));
        var full = !drawn && now - sheathedAt - ChargeDelay >= ChargeTime * FullCharge;
        var step = Spent ? -2 : Mathf.FloorToInt(ki / 20f) + (Ready ? 0 : 100) + (full ? 10 : 0) + (UltCharged ? 1000 : 0);
        if (step != shownKiStep)
        {
            shownKiStep = step;
            Utils.NotifyRoles(SpecifySeer: Player);
        }
    }

    /******** キルされた時 ********/
    public override bool OnCheckMurderAsTarget(MurderInfo info)
    {
        if (info.IsSuicide || info.IsAccident) return true;
        var killer = info.AttemptKiller;
        if (killer == null || killer.GetRoleClass() is Samurai) return true; // サムライ同士は体力で決める
        // 抜刀中か、その相手と立ち合っていれば、体力が 50 より多い間は倒れない
        if (!drawn && !InDuelWith(killer.PlayerId, Player.PlayerId)) return true;
        // 立ち合い中は舌の一撃 (弱いがキルの待ちが短い)。立ち合いの外からの最初の一撃は重い
        var tongue = InDuelWith(killer.PlayerId, Player.PlayerId);
        var left = HpOf(Player.PlayerId) - (tongue ? TongueDamage : KilledDamage);
        if (left <= 0) return true;
        Hp[Player.PlayerId] = left;
        JoinDuel(killer.PlayerId, Player.PlayerId);
        Player.RpcProtectedMurderPlayer(Player);
        // 立ち合いの間は、キルの待ちを短くする (終わったら普通の長さで数え直す)
        TongueUsers.Add(killer.PlayerId);
        killer.SetKillCooldown(TongueCooldown);
        Logger.Info($"{Player.GetNameWithRole()} : {killer.GetNameWithRole()} の{(tongue ? "舌の一撃" : "キル")}を受けた (体力 {left})", nameof(Samurai));
        Utils.NotifyRoles(SpecifySeer: Player);
        Utils.NotifyRoles(SpecifySeer: killer);
        return false;
    }

    /******** 会議 ********/
    public override void OnStartMeeting()
    {
        // 会議で刀は鞘に戻り、気も満ちる。立ち合いも全部畳む
        drawn = false;
        sheathedAt = Time.time;
        ki = KiMax;
        spentUntil = 0f;
        chain = 0;
        ultRunning = false;
        ultVictims.Clear();
        Hp.Clear();
        Duels.Clear();
        DuelStartedAt.Clear();
        CounterAt.Clear();
        ClearDuelExtras();
        if ((CutRestoreMode)OptionCutRestore.GetValue() == CutRestoreMode.Meeting) CutDoors.Clear();
    }
    public override void AfterMeetingTasks()
    {
        sheathedAt = Time.time;
        readyAt = Time.time + ReadyDelay;
        Player.SetKillCooldown(ReadyDelay);
    }

    /******** 道 ********/
    private void UpdatePath()
    {
        if (!fallen && otherKills >= OptionFallKills.GetInt())
        {
            fallen = true;
            carnageKills = 0;
            var others = Main.AllAlivePlayerControls.Count(p => p.PlayerId != Player.PlayerId && !CustomNetObject.Is(p));
            carnageGoal = Mathf.Max(1, (others * OptionCarnageShare.GetInt() + 50) / 100);
            Logger.Info($"{Player.GetNameWithRole()} : 修羅に堕ちた (勝ちに要る数 {carnageGoal})", nameof(Samurai));
            Utils.SendMessageAutoSplit($"修羅に堕ちた。もう誰とも勝てない。\nあと {carnageGoal} 人斬るか、最後の 1 人になれば一人勝ち。", true, Title, Player.PlayerId);
            if (OptionAnnounceFall.GetBool()) Utils.SendMessageAutoSplit("サムライが修羅に堕ちた…", true, Title);
        }
        else if (!fallen && !pathDone && impostorKills >= OptionPathKills.GetInt())
        {
            pathDone = true;
            Logger.Info($"{Player.GetNameWithRole()} : 守の道を極めた", nameof(Samurai));
            Utils.SendMessageAutoSplit("守の道を極めた。生き延びて、クルーと共に勝て。", true, Title, Player.PlayerId);
        }
    }

    // 守の道: クルーが勝った時に、極めていて生きていれば一緒に勝つ
    public bool CheckWin(ref CustomRoles winnerRole)
        => CustomWinnerHolder.WinnerTeam == CustomWinner.Crewmate && pathDone && !fallen && Player.IsAlive();

    /// <summary>修羅の勝ち: 要る数を斬ったか、自分以外の生存者が 1 人以下 (最後の 1 人がインポスターなら決着がつくまで続ける)</summary>
    private bool CheckFallenWinReady()
    {
        if (!fallen || !Player.IsAlive()) return false;
        if (carnageGoal > 0 && carnageKills >= carnageGoal) return true;
        var others = Main.AllAlivePlayerControls.Where(p => p.PlayerId != Player.PlayerId && !CustomNetObject.Is(p) && !p.Is(CountTypes.OutOfGame)).ToList();
        return others.Count == 0 || (others.Count == 1 && !others[0].GetCustomRole().IsImpostor());
    }

    /// <summary>人数の判定 (CheckGameEndPatch) で呼ぶ。勝てる修羅がいれば単独勝利にする</summary>
    public static bool CheckWinByLivingPlayers()
    {
        if (TestMode) return false;
        var winner = Instances.FirstOrDefault(s => s.CheckFallenWinReady());
        if (winner == null) return false;
        CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Samurai);
        CustomWinnerHolder.WinnerIds.Add(winner.Player.PlayerId);
        Logger.Info($"修羅の道の単独勝利: {winner.Player.GetNameWithRole()}", nameof(Samurai));
        return true;
    }

    /// <summary>修羅に堕ちたサムライが生きている間は、クルーもインポスターも人数では勝てない (キル役として数える)</summary>
    public static bool FallenAlive => (TestMode && Instances.Count > 0) || Instances.Any(s => s.fallen && s.Player != null && s.Player.IsAlive());

    /******** 表示 ********/
    // 抜いている間は、全員の画面で名前に刀の印 (「刃」。⚔ は本編の文字に無く四角になる)
    private static string GetMarkOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        if (isForMeeting || seen.GetRoleClass() is not Samurai s || !s.drawn || !seen.IsAlive()) return "";
        return Utils.ColorString(RoleInfo.RoleColor, "刃");
    }

    // 立ち合い中の体力: 本人と、立ち合っている相手に (設定で全員に)
    private static string GetSuffixOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        if (isForMeeting || !seen.IsAlive() || !Hp.TryGetValue(seen.PlayerId, out var hp)) return "";
        if (seer.PlayerId != seen.PlayerId && !InDuelWith(seer.PlayerId, seen.PlayerId) && !OptionShowHpToAll.GetBool()) return "";
        var filled = Mathf.Clamp(Mathf.CeilToInt(hp / 20f), 0, 5);
        var color = hp > 50 ? "#7fff7f" : hp > 25 ? "#ffd84d" : "#ff4d4d";
        var bar = $"<size=70%><color={color}>♥{new string('■', filled)}{new string('□', 5 - filled)}{hp}</color></size>";
        // サムライの相手の自分の画面: 反撃のしかたを知らせる (始まってしばらくは大きく。ペットで反撃はホストだけ)
        if (seer.PlayerId == seen.PlayerId && DuelFoe(seer) != null)
        {
            var big = DuelStartedAt.ContainsKey(seer.PlayerId);
            var fighter = HasKillTimer(seer);
            // ペットで能力を使う役職の人は、ペットが自分の能力になるので回避はない
            var noDodge = IsArmed(seer) && PetAbility.HasPetRole(seer);
            var how = noDodge ? "キルで反撃" : fighter ? "キルで反撃・ペットで回避" : "ペットを撫でて反撃";
            bar += big
                ? $"\n<size=120%><color=#ffd84d>【サムライに斬られている！】{how}しろ！</color></size>"
                : $"\n<size=70%><color=#ffd84d>{how}</color></size>";
            if (fighter && !noDodge) bar += $"<size=70%><color=#9fd8ff>　回避 {DodgeText(seer.PlayerId)}</color></size>";
        }
        return bar;
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || isForMeeting || !Player.IsAlive()) return "";
        var bars = Mathf.Clamp(Mathf.FloorToInt(ki / 20f), 0, 5);
        var kiText = Spent ? "<color=#ff6666>刀が下がった…</color>" : $"気 {new string('■', bars)}{new string('□', 5 - bars)}";
        var state = !Ready ? "構え中…" : drawn ? "抜刀" : UltCharged ? "<color=#ffd84d>納刀(必殺技)</color>" : ChargeSeconds >= ChargeTime * FullCharge ? "納刀(溜め切り)" : "納刀";
        var ult = UltReady && !UltCharged ? "　<color=#ffd84d>必殺技: 溜め切った居合をさらに溜める</color>" : "";
        return Utils.ColorString(RoleInfo.RoleColor, $"{kiText}　{state}") + ult + BindText();
    }

    public override string GetProgressText(bool comms = false)
        => fallen ? Utils.ColorString(new Color32(192, 32, 58, 255), $"[修羅 {carnageKills}/{carnageGoal}]")
        : Utils.ColorString(RoleInfo.RoleColor, $"[守 {impostorKills}/{OptionPathKills.GetInt()}]");
}
