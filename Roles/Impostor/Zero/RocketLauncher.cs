using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Modules;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// ロケットランチャー / RocketLauncher (TOH_Zero・ネタ役・ファントム置き換えのインポスター。SuperNewRoles のロケットランチャーを、ホストだけで動くように作り直した)
/// ・ファントムのボタン 1 回目 (装填): 近くのいちばん近い人をロケットに詰めて担ぐ。詰められた人は自分では歩けず、ロケットランチャーの横についてくる
/// ・ボタン 2 回目 (発射): 向いている方へ、詰めた人ごとロケットを撃ち出す。壁 (設定で人) に当たるか、飛べる長さまで飛ぶと爆発する
///   爆発で、撃ち出された人と、爆発範囲にいる人が死ぬ (壁の向こうには届かない。インポスターは設定で巻き込む)
/// ・設定で、詰めたまま持っていられる時間に上限を付けられる (過ぎると勝手に発射する)
/// ・設定で、普通のキルを使えなくできる。詰めている・飛ばしている間は、普通のキルは使えない
/// ・会議が始まった時に詰めている・飛んでいる人は、会議の後に死ぬ
/// ・装填するとボタンのクールが 0 になり、いつでも発射できる。発射した時に設定のクールが始まる (装填する相手がいない時はクールにならない)
/// ・大乱闘に混ぜられる (大乱闘ではインポスターも詰められ、巻き込まれる)
/// 見た目: ロケットはダミー (CustomNetObject)。体は画面の外に置いて (hideBody)、名前の絵だけを見せる。
/// 詰めた人の体の上に黒い筒を重ね、撃つと筒の後ろに炎が付いて、その人と一緒に飛ぶ。爆発はオレンジの大きな＊
/// </summary>
public sealed class RocketLauncher : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(RocketLauncher),
            player => new RocketLauncher(player),
            CustomRoles.RocketLauncher,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3500,
            SetupOptionItem,
            "ロケットランチャー"
        );
    public RocketLauncher(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    { }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionCooldown;
    private static OptionItem OptionCollideWithPlayers;
    private static OptionItem OptionKillImpostors;
    private static OptionItem OptionExplosionRange;
    private static OptionItem OptionLimitLoadedTime, OptionLoadedTimeLimit;
    private static OptionItem OptionCanUseNormalKill;
    enum OptionName
    {
        RocketLauncherCooldown,
        RocketLauncherCollideWithPlayers,
        RocketLauncherKillImpostors,
        RocketLauncherExplosionRange,
        RocketLauncherLimitLoadedTime,
        RocketLauncherLoadedTimeLimit,
        RocketLauncherCanUseNormalKill,
    }
    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.RocketLauncherCooldown, new(2.5f, 60f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCollideWithPlayers = BooleanOptionItem.Create(RoleInfo, 12, OptionName.RocketLauncherCollideWithPlayers, true, false);
        OptionKillImpostors = BooleanOptionItem.Create(RoleInfo, 13, OptionName.RocketLauncherKillImpostors, false, false);
        OptionExplosionRange = FloatOptionItem.Create(RoleInfo, 14, OptionName.RocketLauncherExplosionRange, new(0.25f, 2f, 0.25f), 0.75f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionLimitLoadedTime = BooleanOptionItem.Create(RoleInfo, 15, OptionName.RocketLauncherLimitLoadedTime, false, false);
        OptionLoadedTimeLimit = FloatOptionItem.Create(RoleInfo, 16, OptionName.RocketLauncherLoadedTimeLimit, new(2.5f, 60f, 2.5f), 10f, false, OptionLimitLoadedTime)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCanUseNormalKill = BooleanOptionItem.Create(RoleInfo, 17, OptionName.RocketLauncherCanUseNormalKill, true, false);
    }

    /******** 決まった数 ********/
    /// <summary>装填できる距離 (本編のキルの距離「普通」くらい)</summary>
    private const float LoadRange = 1.8f;
    /// <summary>ロケットの速さ・飛べる長さ (SuperNewRoles と同じ)</summary>
    private const float Speed = 11.25f, MaxTravel = 18f;
    /// <summary>飛んでいる時に人にぶつかる距離</summary>
    private const float CollideRadius = 0.4f;
    /// <summary>爆発範囲の設定値 1 倍の時の半径</summary>
    private const float RangeToRadius = 2f;
    /// <summary>担いでいる人の位置 (ロケットランチャーの横)</summary>
    private const float HoldSide = 0.5f;
    /// <summary>担いでいる人・飛んでいる人の位置を送る間隔</summary>
    private const float HoldSnapGap = 0.15f, FlySnapGap = 0.1f;
    private const float BlastShowTime = 0.6f;
    /// <summary>ダミーの位置 (体の真ん中) は、当たり判定の位置 (足元) からこれだけ上</summary>
    private const float DummyOffsetY = 0.36f;
    /// <summary>使っていない絵を置く所 (どのマップよりも左)</summary>
    private const float FarX = -50f;
    private const byte ColorBlack = CustomNetObject.ColorBlack, ColorOrange = 4;

    private enum State { Empty, Loaded, Flying }

    /******** この人の状態 ********/
    private State state = State.Empty;
    private byte targetId = byte.MaxValue;
    private float targetSpeedDelta;
    private float loadedAt, lastSnapAt;
    private Vector2 pos, dir;
    private float traveled;
    private Vector2 facing = Vector2.right;
    private Vector2 lastPos;
    private float lastPosAt;
    private CustomNetObject rocket, blast;
    private string rocketSprite;
    private float blastHideAt = -1f;
    private bool dummiesMade;

    private PlayerControl Target => targetId == byte.MaxValue ? null : Utils.GetPlayerById(targetId);
    private Vector2 Far => new(FarX, Player.GetTruePosition().y + DummyOffsetY);

    /******** ボタン ********/
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    /// <summary>装填している間はクール 0 (いつでも発射できる)。それ以外は設定のクール</summary>
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = state == State.Loaded ? 0.01f : Mathf.Max(0.1f, OptionCooldown.GetFloat());
    // 一瞬透明にしてボタンを戻すと、本人の体が透けたままになったり動けなくなったりした (報告 2026-12-15) ので、役職を送り直して戻す
    public override bool ResetsPhantomButtonByRole => true;
    public override string GetAbilityButtonText() => state == State.Loaded ? "発射" : "装填";

    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルクールは変えない
        canResetAbilityCooldown = false; // クールは発射した時に始める
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        if (state == State.Empty) Load();
        else if (state == State.Loaded) Fire();
        return false; // 透明にはならない
    }

    /// <summary>普通のキルは設定で止める。詰めている・飛ばしている間も止める</summary>
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        if (OptionCanUseNormalKill.GetBool() && state == State.Empty) return;
        info.DoKill = false;
        Logger.Info($"{Player.GetNameWithRole()} : 普通のキルは使えない ({state})", nameof(RocketLauncher));
    }

    /// <summary>装填: 近くのいちばん近い人を詰める</summary>
    private void Load()
    {
        var me = Player.GetTruePosition();
        var target = Main.AllAlivePlayerControls
            .Where(p => CanLoad(p) && Vector2.Distance(me, p.GetTruePosition()) <= LoadRange
                && !PhysicsHelpers.AnythingBetween(me, p.GetTruePosition(), Constants.ShipAndObjectsMask, false))
            .OrderBy(p => Vector2.Distance(me, p.GetTruePosition()))
            .FirstOrDefault();
        if (target == null)
        {
            Logger.Info($"{Player.GetNameWithRole()} : 近くに装填できる人がいない", nameof(RocketLauncher));
            return;
        }
        EnsureDummies();
        targetId = target.PlayerId;
        targetSpeedDelta = SetSpeed(target, Main.MinSpeed);
        target.MarkDirtySettings();
        loadedAt = Time.time;
        lastSnapAt = 0f;
        state = State.Loaded;
        SetRocketLook(Draw(facing.x >= 0f ? 0f : 180f, flame: false));
        // クールを 0 にして、すぐ発射できるようにする。ボタンを押した後の本編の処理 (透明の取り消し) でクールが入ることがあるので、その後にもう一度
        ResetButton();
        var id = Player.PlayerId;
        _ = new LateTask(() =>
        {
            if (Player != null && Player.PlayerId == id && state == State.Loaded) ResetButton();
        }, VanishCancelAppearDelay + 0.2f, "RocketLauncher.ZeroCooldown");
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} をロケットに詰めた", nameof(RocketLauncher));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>発射: 向いている方へ撃ち出す</summary>
    private void Fire()
    {
        var target = Target;
        if (target == null || !target.IsAlive()) { Release(); return; }
        dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        pos = HoldPosition();
        traveled = 0f;
        lastSnapAt = 0f;
        state = State.Flying;
        SetRocketLook(Draw(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, flame: true));
        ResetButton(); // 設定のクールで数え始める
        if (OptionCanUseNormalKill.GetBool()) Player.SetKillCooldown();
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} を発射した", nameof(RocketLauncher));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>今のクール (装填中は 0・それ以外は設定) を送って、ボタンのクールを数え直す</summary>
    private void ResetButton()
    {
        if (Player == null || !Player.IsAlive()) return;
        Player.MarkDirtySettings();
        Player.RpcResetAbilityCooldown();
    }

    /// <summary>詰めた人を離す (速さを戻す)</summary>
    private void Release()
    {
        var wasLoaded = state == State.Loaded;
        var target = Target;
        if (target != null && Main.AllPlayerSpeed.ContainsKey(target.PlayerId))
        {
            Main.AllPlayerSpeed[target.PlayerId] -= targetSpeedDelta;
            target.MarkDirtySettings();
        }
        targetSpeedDelta = 0f;
        targetId = byte.MaxValue;
        state = State.Empty;
        rocket?.MoveTo(Far);
        // 撃たずに離した時 (詰めた人がベントに入ったなど) は、クールを設定の長さに戻す
        if (wasLoaded && GameStates.IsInTask) ResetButton();
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>pc の速さを value にして、変えた量を返す</summary>
    private static float SetSpeed(PlayerControl pc, float value)
    {
        if (!Main.AllPlayerSpeed.TryGetValue(pc.PlayerId, out var current)) return 0f;
        Main.AllPlayerSpeed[pc.PlayerId] = value;
        return value - current;
    }

    private Vector2 HoldPosition() => Player.GetTruePosition() + new Vector2(facing.x >= 0f ? HoldSide : -HoldSide, 0f);

    /******** 毎フレーム ********/
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        if (!dummiesMade && Player.IsAlive()) EnsureDummies();
        var now = Time.time;
        if (blastHideAt > 0f && now >= blastHideAt) { blastHideAt = -1f; blast?.MoveTo(Far); }

        // 向き: 動いた方向 (止まっている間は前の向き)
        if (now - lastPosAt >= 0.1f)
        {
            var p = Player.GetTruePosition();
            var d = p - lastPos;
            if (lastPosAt > 0f && d.sqrMagnitude > 0.0025f && d.sqrMagnitude < 4f)
            {
                var flipped = (d.x >= 0f) != (facing.x >= 0f) && Mathf.Abs(d.x) > 0.01f;
                facing = d.normalized;
                if (flipped && state == State.Loaded) SetRocketLook(Draw(facing.x >= 0f ? 0f : 180f, flame: false));
            }
            lastPos = p;
            lastPosAt = now;
        }

        if (state == State.Empty) return;
        var target = Target;
        if (!Player.IsAlive()) { Release(); return; }
        if (target == null || target.Data == null || target.Data.Disconnected || !target.IsAlive()) { Release(); return; }

        if (state == State.Loaded)
        {
            if (target.inVent) { Release(); return; }
            // 詰めた人がほかの力で遠くへ飛ばされた (大乱闘の生き返りなど) 時は離す
            if (Vector2.Distance(target.GetTruePosition(), HoldPosition()) > 4f) { Release(); return; }
            if (OptionLimitLoadedTime.GetBool() && now - loadedAt >= OptionLoadedTimeLimit.GetFloat()) { Fire(); return; }
            if (now - lastSnapAt < HoldSnapGap || Player.onLadder || Player.inMovingPlat || Player.inVent) return;
            lastSnapAt = now;
            var hold = HoldPosition();
            if ((target.GetTruePosition() - hold).sqrMagnitude > 0.0025f)
            {
                target.RpcSnapTo(hold);
                rocket?.MoveTo(hold + new Vector2(0f, DummyOffsetY));
            }
            return;
        }

        // 飛んでいる: 壁・人に当たるか、飛べる長さまで飛んだら爆発
        var step = Speed * Time.fixedDeltaTime;
        if (PhysicsHelpers.AnyNonTriggersBetween(pos, dir, step, Constants.ShipAndObjectsMask)) { Explode(target); return; }
        pos += dir * step;
        traveled += step;
        if (traveled >= MaxTravel || (OptionCollideWithPlayers.GetBool() && HitsSomeone(target))) { Explode(target); return; }
        if (now - lastSnapAt >= FlySnapGap)
        {
            lastSnapAt = now;
            target.RpcSnapTo(pos);
            rocket?.MoveTo(pos + new Vector2(0f, DummyOffsetY));
        }
    }

    private bool HitsSomeone(PlayerControl launched)
        => Main.AllAlivePlayerControls.Any(p => p.PlayerId != Player.PlayerId && p.PlayerId != launched.PlayerId && !CustomNetObject.Is(p)
            && !p.inVent && Vector2.Distance(pos, p.GetTruePosition()) <= CollideRadius);

    /******** 爆発 ********/
    private void Explode(PlayerControl launched)
    {
        var at = pos;
        launched.RpcSnapTo(at);
        rocket?.MoveTo(Far);
        var radius = OptionExplosionRange.GetFloat() * RangeToRadius;
        if (blast != null && !blast.IsGone)
        {
            blast.SetLook(ColorOrange, BlastSprite(radius));
            blast.MoveTo(at + new Vector2(0f, DummyOffsetY));
            blastHideAt = Time.time + BlastShowTime;
        }
        var killed = 0;
        if (Kill(launched)) killed++;
        foreach (var t in Main.AllAlivePlayerControls.ToArray())
        {
            if (t.PlayerId == launched.PlayerId || !CanBlast(t)) continue;
            var p = t.GetTruePosition();
            if (Vector2.Distance(at, p) > radius) continue;
            if (PhysicsHelpers.AnythingBetween(at, p, Constants.ShipAndObjectsMask, false)) continue; // 壁の向こうには届かない
            if (Kill(t)) killed++;
        }
        Logger.Info($"{Player.GetNameWithRole()} のロケットが爆発 (倒した人 {killed})", nameof(RocketLauncher));
        if (killed > 0) Player.KillFlash();
        Release();
    }

    /// <summary>詰められる人 (自分・ダミー・ベントの中・はしご・動く床の上は詰めない。インポスターは大乱闘の時だけ)</summary>
    private bool CanLoad(PlayerControl t)
        => t != null && t.IsAlive() && t.PlayerId != Player.PlayerId && !CustomNetObject.Is(t)
            && !t.inVent && !t.onLadder && !t.inMovingPlat && !IsOtherRocketTarget(t)
            && (BrawlMode.InGame || t.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor);

    /// <summary>爆発に巻き込まれる人 (インポスターは設定・大乱闘の時だけ)</summary>
    private bool CanBlast(PlayerControl t)
        => t != null && t.IsAlive() && t.PlayerId != Player.PlayerId && !CustomNetObject.Is(t) && !t.inVent && !t.inMovingPlat
            && (BrawlMode.InGame || OptionKillImpostors.GetBool() || t.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor);

    /// <summary>ほかのロケットランチャーがもう詰めている人</summary>
    private bool IsOtherRocketTarget(PlayerControl t)
        => Main.AllPlayerControls.Any(p => p.PlayerId != Player.PlayerId && p.GetRoleClass() is RocketLauncher rl && rl.targetId == t.PlayerId);

    private bool Kill(PlayerControl target)
    {
        if (target == null || !target.IsAlive()) return false;
        var info = new MurderInfo(Player, target, Player, target);
        if (!CustomRoleManager.RunGuards(info, target.GetRoleClass()) || !info.CanKill || !info.DoKill)
        {
            Logger.Info($"{Player.GetNameWithRole()} のロケットが {target.GetNameWithRole()} のガードに止められた", nameof(RocketLauncher));
            return false;
        }
        PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Bombed;
        // 倒した人が相手の所へ移らないように、相手が自分で倒れる形にする (キルされた時の能力にはロケットランチャーが倒したと伝える)
        target.SetRealKiller(Player);
        CustomRoleManager.CheckMurderInfos[target.PlayerId] = new MurderInfo(Player, target, target, target);
        target.RpcMurderPlayer(target);
        return true;
    }

    /******** 見た目 ********/
    private void SetRocketLook(string sprite)
    {
        if (rocket == null || rocket.IsGone || sprite == rocketSprite) return;
        rocketSprite = sprite;
        rocket.SetLook(ColorBlack, sprite);
    }

    /// <summary>ダミーを用意する (すぐには映らない。イントロ明け 13 秒・会議明け 10 秒の決まりを満たしてから出る)</summary>
    private void EnsureDummies()
    {
        if (dummiesMade || !AmongUsClient.Instance.AmHost) return;
        dummiesMade = true;
        rocketSprite = Draw(0f, flame: false);
        if (rocket == null || rocket.IsGone) rocket = CustomNetObject.Create(rocketSprite, Far, ColorBlack, hideBody: true);
        if (blast == null || blast.IsGone) blast = CustomNetObject.Create(BlastSprite(OptionExplosionRange.GetFloat() * RangeToRadius), Far, ColorOrange, hideBody: true);
    }

    private void ReleaseDummies()
    {
        rocket?.Despawn();
        blast?.Despawn();
        rocket = blast = null;
        dummiesMade = false;
    }

    /// <summary>
    /// ロケットの絵 (名前の文字で描く)。angle 度の向きの黒い筒。先は丸い弾頭 (赤)・後ろに羽根 (灰)・真ん中に黄色い帯。
    /// flame なら後ろに炎 (オレンジ・黄)。真ん中が筒の真ん中 (詰めた人の体の真ん中)
    /// </summary>
    private static string Draw(float angle, bool flame)
    {
        const string body = "#2b2f36", fin = "#7d8590", band = "#f2c230", tip = "#d9412f", fire = "#ff7a1a", fire2 = "#ffd24a";
        // (文字, 色, 大きさ, 筒に沿った位置 (前が +), 横のずれ)
        var parts = new List<(string g, string c, float s, float along, float side)>
        {
            ("■", fin, 0.8f, -1.25f, 0.45f),
            ("■", fin, 0.8f, -1.25f, -0.45f),
            ("■", body, 1.2f, -0.7f, 0f),
            ("■", body, 1.2f, 0.3f, 0f),
            ("●", tip, 1.2f, 0.95f, 0f),
            ("━", band, 1.3f, -0.2f, 0f),
        };
        if (flame)
        {
            parts.Insert(0, ("●", fire, 1.1f, -2.0f, 0f));
            parts.Insert(1, ("●", fire2, 0.65f, -1.75f, 0f));
        }
        var rad = angle * Mathf.Deg2Rad;
        var fwd = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        var left = new Vector2(-fwd.y, fwd.x);
        var b = new NameArt.Builder(7f, 4f);
        foreach (var (g, c, s, along, side) in parts)
        {
            var at = fwd * along + left * side;
            // 「━」は筒に直角 (帯)。四角は筒と同じ向き
            var rot = g == "●" ? 0f : g == "━" ? angle + 90f : angle;
            // NameArt.Builder は文字の左の端を置く前提で大きさの半分だけ左へずらすが、実際は文字の真ん中がその位置に来るので、そのぶん右へ戻す
            b.Put(g, c, s, at.x + s / 2f, at.y, rot);
        }
        return b.Build();
    }

    private static string BlastSprite(float radius) => $"<size={Mathf.Max(600, Mathf.RoundToInt(300f * radius))}%><color=#ff7a1a>＊</color></size>";

    /******** 会議・死亡 ********/
    public override void OnStartMeeting()
    {
        // 会議が始まった時に詰めている・飛んでいる人は、会議の後に死ぬ
        var target = Target;
        if (state != State.Empty && target != null && target.IsAlive())
        {
            target.SetRealKiller(Player);
            MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Bombed, target.PlayerId);
            Logger.Info($"{Player.GetNameWithRole()} : 会議が始まったので {target.GetNameWithRole()} は会議の後に死ぬ", nameof(RocketLauncher));
        }
        if (state != State.Empty) Release();
        // ダミーは会議の前に全部消える (CustomNetObject.HideForMeeting)。会議の後に出し直す
        rocket = blast = null;
        dummiesMade = false;
        blastHideAt = -1f;
    }
    public override void AfterMeetingTasks()
    {
        if (Player.IsAlive()) EnsureDummies();
        else ReleaseDummies();
    }
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        if (state != State.Empty) Release();
        ReleaseDummies();
    }
    public override void OnDestroy()
    {
        if (state != State.Empty) Release();
        ReleaseDummies();
    }

    /******** 表示 ********/
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || seer == null || seer.PlayerId != Player.PlayerId || (seen != null && seen.PlayerId != Player.PlayerId)) return "";
        return state switch
        {
            State.Loaded => $"<color=#ff7a1a>装填中: {Target?.GetRealName() ?? "?"}</color> <color=#bbbbbb>(ボタンで発射)</color>",
            State.Flying => "<color=#ff7a1a>ロケット 飛行中</color>",
            _ => "",
        };
    }
}
