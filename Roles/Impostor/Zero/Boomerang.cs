using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Modules;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// ブーメラン使い / Boomerang (TOH_Zero・ファントム置き換えのインポスター)
/// ・ファントムのボタンで、向いている方へブーメランを投げる。飛距離まで飛ぶ (壁に当たったらそこで折り返す) と、投げた地点まで戻って地面に落ちる
/// ・落ちている間にもう一度ボタンを押すと、ブーメランが自分の所まで飛んで戻ってくる。歩いて拾ってもいい (拾えるのは自分だけ)
/// ・飛んでいる間 (行き・帰り・呼び戻し) は、通り道にいる人を倒す (インポスターには当たらない。大乱闘では誰にでも当たる)
/// ・1 回投げて倒せる人数を制限できる (設定。投げてから手元に戻るまで)
/// ・手元にない間は投げられず、キルボタンも効かない。手元に戻った時にボタンのクールとキルクールが始まる
/// ・普通のキルをすると、ブーメランのクールも始まる (設定)
/// ・会議・死亡で手元に戻る
/// 見た目: ブーメランはダミー (CustomNetObject)。体は画面の外に置いて (hideBody)、名前の絵だけを見せる。
/// 向きを 90 度ずつ変えた絵を 4 体用意して、飛んでいる間は順に切り替えてくるくる回して見せる。大きさは設定で変えられる
/// </summary>
public sealed class Boomerang : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Boomerang),
            player => new Boomerang(player),
            CustomRoles.Boomerang,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3400,
            SetupOptionItem,
            "ブーメラン使い"
        );
    public Boomerang(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    { }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionRange;
    private static OptionItem OptionThrowSpeed;
    private static OptionItem OptionReturnSpeed;
    private static OptionItem OptionCooldown;
    private static OptionItem OptionHitRange;
    private static OptionItem OptionHasKillLimit, OptionKillLimit;
    private static OptionItem OptionSize;
    private static OptionItem OptionKillResetsCooldown;
    enum OptionName
    {
        BoomerangRange,
        BoomerangThrowSpeed,
        BoomerangReturnSpeed,
        BoomerangCooldown,
        BoomerangHitRange,
        BoomerangHasKillLimit,
        BoomerangKillLimit,
        BoomerangSize,
        BoomerangKillResetsCooldown,
    }
    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRange = FloatOptionItem.Create(RoleInfo, 11, OptionName.BoomerangRange, new(1f, 50f, 1f), 20f, false);
        OptionThrowSpeed = FloatOptionItem.Create(RoleInfo, 12, OptionName.BoomerangThrowSpeed, new(1f, 20f, 0.5f), 8f, false);
        OptionReturnSpeed = FloatOptionItem.Create(RoleInfo, 13, OptionName.BoomerangReturnSpeed, new(1f, 10f, 0.5f), 5f, false);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 14, OptionName.BoomerangCooldown, new(0f, 60f, 1f), 15f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionHitRange = FloatOptionItem.Create(RoleInfo, 15, OptionName.BoomerangHitRange, new(1f, 5f, 0.1f), 2f, false);
        OptionHasKillLimit = BooleanOptionItem.Create(RoleInfo, 16, OptionName.BoomerangHasKillLimit, false, false);
        OptionKillLimit = IntegerOptionItem.Create(RoleInfo, 17, OptionName.BoomerangKillLimit, new(1, 14, 1), 1, false, OptionHasKillLimit)
            .SetValueFormat(OptionFormat.Players);
        OptionSize = FloatOptionItem.Create(RoleInfo, 18, OptionName.BoomerangSize, new(0.5f, 2f, 0.1f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionKillResetsCooldown = BooleanOptionItem.Create(RoleInfo, 19, OptionName.BoomerangKillResetsCooldown, true, false);
    }

    /******** 決まった数 ********/
    /// <summary>ダミーの位置 (体の真ん中) は、当たり判定の位置 (足元) からこれだけ上</summary>
    private const float DummyOffsetY = 0.36f;
    /// <summary>キル判定の範囲の設定値は通り道の幅。当たるのは通り道からその半分の距離まで</summary>
    private const float HitRangeToRadius = 0.5f;
    private const float PickUpRadius = 0.8f, CatchRadius = 0.6f;
    /// <summary>回す速さ (絵を 1 枚進める間隔)・位置を送る間隔</summary>
    private const float FrameGap = 0.1f;
    private const int Frames = 4;
    private const byte ColorBrown = CustomNetObject.ColorBrown;
    /// <summary>使っていない絵を置く所 (どのマップよりも左。高さは今の高さのままにして、体を離す距離が変わらないようにする)</summary>
    private const float FarX = -50f;
    private Vector2 Far => new(FarX, (state == State.Hand ? Player.GetTruePosition() : pos).y + DummyOffsetY);

    private enum State { Hand, Out, Back, Landed, Recall }

    /******** この人の状態 ********/
    private State state = State.Hand;
    private Vector2 pos, throwFrom, dir;
    private float traveled;
    private Vector2 facing = Vector2.right;
    private Vector2 lastPos;
    private float lastPosAt, frameAt;
    private int frame, shownFrame = -1;
    private readonly CustomNetObject[] dummies = new CustomNetObject[Frames];
    private bool dummiesMade;
    /// <summary>今の飛び (行き・帰り・呼び戻し) で当てた人。ガードに止められた人に毎フレーム当てないように</summary>
    private readonly HashSet<byte> struck = new();
    /// <summary>今投げているブーメランで倒した人数 (投げてから手元に戻るまで。ガードに止められた人は数えない)</summary>
    private int killsThisThrow;
    private bool ReachedKillLimit => OptionHasKillLimit.GetBool() && killsThisThrow >= OptionKillLimit.GetInt();

    private bool Holding => state == State.Hand;
    private bool Flying => state is State.Out or State.Back or State.Recall;

    /******** ボタン ********/
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = Mathf.Max(0.1f, OptionCooldown.GetFloat());
    public override string GetAbilityButtonText() => state == State.Landed ? "呼び戻す" : "投げる";

    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルクールは変えない
        // ボタンのクールは手元に戻った時に始める (落ちたらすぐ呼び戻せるように)
        canResetAbilityCooldown = false;
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        if (state == State.Hand) Throw();
        else if (state == State.Landed) Recall();
        return false; // 透明にはならない
    }

    /// <summary>ブーメランが手元にない間は、キルボタンも効かない</summary>
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (Holding || info.IsSuicide) return;
        info.DoKill = false;
        Logger.Info($"{Player.GetNameWithRole()} : ブーメランが手元にないのでキルできない", nameof(Boomerang));
    }

    /// <summary>普通のキル (ブーメランが手元にある時) をしたら、ブーメランのクールも始める (設定)。ブーメランで倒した時は手元にないので入らない</summary>
    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (info.IsSuicide || state != State.Hand || !OptionKillResetsCooldown.GetBool() || !Player.IsAlive()) return;
        Player.RpcResetAbilityCooldown();
        Logger.Info($"{Player.GetNameWithRole()} : 普通のキルをしたので、ブーメランのクールを始めた", nameof(Boomerang));
    }

    private void Throw()
    {
        EnsureDummies();
        throwFrom = pos = Player.GetTruePosition();
        dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        traveled = 0f;
        killsThisThrow = 0;
        struck.Clear();
        state = State.Out;
        frameAt = 0f;
        Logger.Info($"{Player.GetNameWithRole()} : ブーメランを投げた", nameof(Boomerang));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    private void Recall()
    {
        struck.Clear();
        state = State.Recall;
        frameAt = 0f;
        Logger.Info($"{Player.GetNameWithRole()} : ブーメランを呼び戻した", nameof(Boomerang));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>手元に戻った。startCooldown ならボタンのクールを始める</summary>
    private void Catch(bool startCooldown)
    {
        if (state == State.Hand) return;
        state = State.Hand;
        struck.Clear();
        HideAll();
        if (startCooldown && Player != null && Player.IsAlive())
        {
            Player.RpcResetAbilityCooldown();
            Player.SetKillCooldown(); // キルクールも最初から
            Logger.Info($"{Player.GetNameWithRole()} : ブーメランが手元に戻った (ボタンとキルのクールを始めた)", nameof(Boomerang));
            Utils.NotifyRoles(SpecifySeer: Player);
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
            var p = Player.GetTruePosition();
            var d = p - lastPos;
            if (lastPosAt > 0f && d.sqrMagnitude > 0.0025f && d.sqrMagnitude < 4f) facing = d.normalized;
            lastPos = p;
            lastPosAt = now;
        }

        if (state == State.Hand) return;
        if (!Player.IsAlive()) { Catch(false); return; }

        var dt = Time.fixedDeltaTime;
        var from = pos;
        switch (state)
        {
            case State.Out:
                {
                    var step = OptionThrowSpeed.GetFloat() * dt;
                    // 壁に当たるか、飛距離まで飛んだら折り返す
                    if (PhysicsHelpers.AnyNonTriggersBetween(pos, dir, step, Constants.ShipAndObjectsMask)) { TurnBack(); break; }
                    pos += dir * step;
                    traveled += step;
                    if (traveled >= OptionRange.GetFloat()) TurnBack();
                    break;
                }
            case State.Back:
                // 投げた地点まで戻って、そこに落ちる。戻ってくる途中で自分が触れたら受け止める
                if (!Player.inVent && Vector2.Distance(pos, Player.GetTruePosition()) <= PickUpRadius) { Catch(true); return; }
                if (MoveToward(throwFrom, OptionReturnSpeed.GetFloat() * dt))
                {
                    state = State.Landed;
                    Logger.Info($"{Player.GetNameWithRole()} : ブーメランが投げた地点に落ちた", nameof(Boomerang));
                    Utils.NotifyRoles(SpecifySeer: Player);
                }
                break;
            case State.Recall:
                // 自分の所まで飛んでくる (壁は抜ける)
                MoveToward(Player.GetTruePosition(), OptionReturnSpeed.GetFloat() * dt);
                if (Vector2.Distance(pos, Player.GetTruePosition()) <= CatchRadius) { Catch(true); return; }
                break;
            case State.Landed:
                // 落ちているブーメランは自分だけが拾える
                if (!Player.inVent && Vector2.Distance(pos, Player.GetTruePosition()) <= PickUpRadius) { Catch(true); return; }
                break;
        }
        if (Flying) HitAlong(from, pos);
        UpdateLook(now);
    }

    private void TurnBack()
    {
        state = State.Back;
        struck.Clear(); // 帰りでもう一度当たる
    }

    /// <summary>target へ step だけ近づく。着いたら true</summary>
    private bool MoveToward(Vector2 target, float step)
    {
        var d = target - pos;
        if (d.magnitude <= step) { pos = target; return true; }
        pos += d.normalized * step;
        return false;
    }

    /******** 倒す ********/
    private void HitAlong(Vector2 a, Vector2 b)
    {
        var radius = OptionHitRange.GetFloat() * HitRangeToRadius;
        var killed = false;
        foreach (var t in Main.AllAlivePlayerControls.ToArray())
        {
            if (ReachedKillLimit) break; // 1 回で倒せる人数に達したら、残りの道では誰にも当たらない
            if (!CanHit(t) || struck.Contains(t.PlayerId)) continue;
            if (DistanceToSegment(t.GetTruePosition(), a, b) > radius) continue;
            struck.Add(t.PlayerId);
            if (Kill(t)) { killed = true; killsThisThrow++; }
        }
        if (killed) Player.KillFlash();
    }

    /// <summary>当たる人 (自分・インポスター陣営・ダミー・ベントの中などは当たらない)</summary>
    private bool CanHit(PlayerControl t)
        => t != null && t.IsAlive() && t.PlayerId != Player.PlayerId && !CustomNetObject.Is(t)
            && !t.inVent && !t.inMovingPlat && (BrawlMode.InGame || t.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor)
            && !(Christmas.LoversBombOnly && Christmas.IsProtectedLover(t));

    private bool Kill(PlayerControl target)
    {
        var info = new MurderInfo(Player, target, Player, target);
        if (!CustomRoleManager.RunGuards(info, target.GetRoleClass()) || !info.CanKill || !info.DoKill)
        {
            Logger.Info($"{Player.GetNameWithRole()} のブーメランが {target.GetNameWithRole()} のガードに止められた", nameof(Boomerang));
            return false;
        }
        PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Kill;
        // 倒した人が相手の所へ移らないように、相手が自分で倒れる形にする (キルされた時の能力にはブーメラン使いが倒したと伝える)
        target.SetRealKiller(Player);
        CustomRoleManager.CheckMurderInfos[target.PlayerId] = new MurderInfo(Player, target, target, target);
        target.RpcMurderPlayer(target);
        Logger.Info($"{Player.GetNameWithRole()} のブーメランが {target.GetNameWithRole()} に当たった", nameof(Boomerang));
        return true;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var len = ab.sqrMagnitude;
        if (len < 0.000001f) return Vector2.Distance(p, a);
        var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len);
        return Vector2.Distance(p, a + ab * t);
    }

    /******** 見た目 ********/
    /// <summary>飛んでいる間は 0.1 秒ごとに絵を 1 枚進めて (90 度回して) 今の位置に出す。落ちている間は動かさない</summary>
    private void UpdateLook(float now)
    {
        if (now < frameAt) return;
        frameAt = now + FrameGap;
        if (Flying) frame = (frame + 1) % Frames;
        var d = dummies[frame];
        if (d == null || d.IsGone) return;
        if (shownFrame >= 0 && shownFrame != frame) dummies[shownFrame]?.MoveTo(Far);
        if (state == State.Landed && shownFrame == frame) return; // 落ちている間は送り直さない
        d.MoveTo(pos + new Vector2(0f, DummyOffsetY));
        shownFrame = frame;
    }

    private void HideAll()
    {
        foreach (var d in dummies) d?.MoveTo(Far);
        shownFrame = -1;
    }

    /// <summary>ダミーを用意する (すぐには映らない。イントロ明け 13 秒・会議明け 10 秒の決まりを満たしてから出る)</summary>
    private void EnsureDummies()
    {
        if (dummiesMade || !AmongUsClient.Instance.AmHost) return;
        dummiesMade = true;
        var size = OptionSize.GetFloat();
        for (var i = 0; i < Frames; i++)
            if (dummies[i] == null || dummies[i].IsGone) dummies[i] = CustomNetObject.Create(Draw(-90f * i, size), Far, ColorBrown, hideBody: true);
        shownFrame = -1;
    }

    private void ReleaseDummies()
    {
        for (var i = 0; i < Frames; i++)
        {
            dummies[i]?.Despawn();
            dummies[i] = null;
        }
        dummiesMade = false;
        shownFrame = -1;
    }

    /// <summary>
    /// ブーメランの絵 (名前の文字で描く)。「く」の字に 104 度開いた木のブーメラン。
    /// 腕は向きをそろえた四角を 2 つ重ねた太い棒 (継ぎ目が出ない)・付け根は丸・先は赤い丸・腕の真ん中に明るい線。
    /// 回る中心は形の重心 (本物のブーメランのように、腕の間の点を中心に回る)。spin 度だけ回し、size 倍の大きさにする
    /// </summary>
    private static string Draw(float spin, float size)
    {
        const string wood = "#c47a3a", light = "#f0c58a", red = "#d9412f";
        const float half = 52f; // 腕の開き (片側)
        // (文字, 色, 大きさ, 付け根からの距離, 腕の向き。付け根の丸は 0)
        var parts = new List<(string g, string c, float s, float d, float a)> { ("●", wood, 1f, 0f, 0f) };
        foreach (var side in new[] { -1f, 1f })
        {
            var a = -90f + side * half;
            parts.Add(("■", wood, 1f, 0.55f, a));
            parts.Add(("■", wood, 0.95f, 1.45f, a));
            parts.Add(("━", light, 1.5f, 1.1f, a));
        }
        foreach (var side in new[] { -1f, 1f }) parts.Add(("●", red, 0.85f, 2.15f, -90f + side * half));
        // 重心 (明るい線は数えない)
        Vector2 At((string g, string c, float s, float d, float a) p) => new Vector2(Mathf.Cos(p.a * Mathf.Deg2Rad), Mathf.Sin(p.a * Mathf.Deg2Rad)) * p.d;
        var body = parts.Where(p => p.g != "━").ToList();
        var center = body.Aggregate(Vector2.zero, (sum, p) => sum + At(p)) / body.Count;
        var rot = Quaternion.Euler(0f, 0f, spin);
        var b = new NameArt.Builder(6f * size, 4f * size);
        foreach (var p in parts)
        {
            var at = (Vector2)(rot * (At(p) - center)) * size;
            var s = p.s * size;
            // NameArt.Builder は文字の左の端を置く前提で大きさの半分だけ左へずらすが、実際は文字の真ん中がその位置に来るので、そのぶん右へ戻す
            b.Put(p.g, p.c, s, at.x + s / 2f, at.y, p.g == "●" ? 0f : p.a + spin);
        }
        return b.Build();
    }

    /******** 会議・死亡 ********/
    public override void OnStartMeeting()
    {
        // 会議でブーメランは手元に戻る (クールは会議明けに本編が入れ直す)
        Catch(false);
        // ダミーは会議の前に全部消える (CustomNetObject.HideForMeeting)。会議の後に出し直す
        for (var i = 0; i < Frames; i++) dummies[i] = null;
        dummiesMade = false;
        shownFrame = -1;
    }
    public override void AfterMeetingTasks()
    {
        if (Player.IsAlive()) EnsureDummies();
        else ReleaseDummies();
    }
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        Catch(false);
        ReleaseDummies();
    }
    public override void OnDestroy() => ReleaseDummies();

    /******** 表示 ********/
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || seer == null || seer.PlayerId != Player.PlayerId || (seen != null && seen.PlayerId != Player.PlayerId)) return "";
        return state switch
        {
            State.Out or State.Back => "<color=#f6d49a>ブーメラン 飛行中</color>",
            State.Landed => "<color=#f6d49a>ブーメラン 落ちている</color> <color=#bbbbbb>(拾う・ボタンで呼び戻す)</color>",
            State.Recall => "<color=#f6d49a>ブーメラン 戻ってくる</color>",
            _ => "",
        };
    }
}
