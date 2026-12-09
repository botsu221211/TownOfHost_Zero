using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Modules;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// ブリザード / Blizzard (TOH_Zero・クリスマス役職。12月は普通の役職、1月からはネタ役)
/// 「すべてを白銀の世界に沈めてあげよう」
/// ・ファントムのボタンを押すと、ためる時間(設定)の後に、ブリザードのいる場所にどでかい氷の結晶が出る。結晶はそこからゆっくり下へ落ちていく
///   結晶に設定の秒数触れ続けた人は死ぬ(インポスターには当たらない)。ためている間は動けない。結晶が出た後は自由に動ける(結晶はその場に残る)
/// ・結晶の近くにいる人は、視界が極端に狭くなる(ブリザード本人はならない)
/// 画像は送れないので、結晶は「ダミー」(CustomNetObject)の名前の巨大な文字で見せ、落ちるのに合わせてダミーを動かす
/// </summary>
public sealed class Blizzard : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Blizzard),
            player => new Blizzard(player),
            CustomRoles.Blizzard,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 2900,
            SetupOptionItem,
            "ブリザード"
        );
    public Blizzard(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        KillCooltimer = Options.DefaultKillCooldown;
        usesLeft = OptionUses.GetInt();
        active = false;
        Instances.Add(this);
    }
    public override void OnDestroy()
    {
        Stop(false);
        Instances.Remove(this);
    }

    private static OptionItem OptionLifetime;
    private static OptionItem OptionUses;
    private static OptionItem OptionCooldown;
    private static OptionItem OptionVision;
    private static OptionItem OptionTouchTime;
    private static OptionItem OptionChargeTime;
    private static OptionItem OptionVisionRadius;
    enum OptionName
    {
        BlizzardLifetime,
        BlizzardUses,
        BlizzardCooldown,
        BlizzardVision,
        BlizzardTouchTime,
        BlizzardChargeTime,
        BlizzardVisionRadius,
    }

    private static void SetupOptionItem()
    {
        OptionLifetime = FloatOptionItem.Create(RoleInfo, 10, OptionName.BlizzardLifetime, new(1f, 60f, 0.5f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionUses = IntegerOptionItem.Create(RoleInfo, 11, OptionName.BlizzardUses, new(0, 10, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 12, OptionName.BlizzardCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionVision = FloatOptionItem.Create(RoleInfo, 13, OptionName.BlizzardVision, new(0.05f, 1f, 0.05f), 0.3f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionTouchTime = FloatOptionItem.Create(RoleInfo, 14, OptionName.BlizzardTouchTime, new(0f, 10f, 0.5f), 2f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 15, OptionName.BlizzardChargeTime, new(0f, 15f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionVisionRadius = FloatOptionItem.Create(RoleInfo, 16, OptionName.BlizzardVisionRadius, new(0.5f, 20f, 0.5f), 4f, false);
    }
    float KillCooltimer;
    private static readonly List<Blizzard> Instances = new();
    /// <summary>結晶が出ているブリザードがいるか(名前を全員分送り直す・視界を狭める)</summary>
    public static bool AnyActive => Instances.Any(b => b.active);

    // ───── 結晶の動き(ゲームの中の距離) ─────
    /// <summary>落ちる速さ(1 秒あたり)。ゆっくり</summary>
    private const float FallSpeed = 0.6f;
    /// <summary>落ちる距離の上限(これより下には行かず、消えるまでそこに留まる)</summary>
    private const float MaxFall = 8f;
    /// <summary>結晶が出る高さ(足元から)。0 = ブリザードのいる場所に出る</summary>
    private const float StartHeight = 0f;
    /// <summary>結晶の当たり判定の半径(波動砲の★の 2 倍くらいの大きさ)</summary>
    private const float HitRadius = 2.0f;

    // ───── 結晶の見た目(ダミー) ─────
    /// <summary>ダミーの名前に出す結晶(波動砲の★の 2 倍の大きさ)</summary>
    private const string CrystalSprite = "<size=1600%><color=#bff4ff>＊</color></size>";
    /// <summary>ダミーの位置(体の真ん中)は、当たり判定の位置(足元)からこれだけ上</summary>
    private const float DummyOffsetY = 0.36f;
    /// <summary>ダミーを動かす間隔(秒)。結晶が動いて見える細かさ</summary>
    private const float MoveInterval = 0.25f;
    /// <summary>ためる時間が終わってもダミーが出ていない時、結晶を出すのを待つ最大の秒数</summary>
    private const float MaxWaitForDummy = 3f;

    private int usesLeft;
    private bool active;
    /// <summary>ボタンを押してから結晶が出るまでの、ためている間</summary>
    private bool charging;
    private float chargeTimer;
    /// <summary>人 → 結晶に続けて触れている秒数</summary>
    private readonly Dictionary<byte, float> touching = new();
    private float timer;
    private float moveTimer;
    /// <summary>結晶を降らせる場所(ボタンを押した時のブリザードの足元)</summary>
    private Vector2 anchor;
    /// <summary>結晶の見た目のダミー</summary>
    private CustomNetObject crystal;
    /// <summary>ためている間に止めた足の速さ(戻す時に使う)</summary>
    private float savedSpeed;
    /// <summary>今、結晶の近くで視界が狭くなっている人</summary>
    private readonly HashSet<byte> blinded = new();

    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    public override bool CanUseAbilityButton() => Player.IsAlive() && usesLeft > 0;

    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = KillCooltimer; 
        canResetAbilityCooldown = true;
        if (!AmongUsClient.Instance.AmHost) return false;
        if (active || charging || usesLeft <= 0 || !Player.IsAlive()) return false;
        usesLeft--;
        charging = true;
        chargeTimer = 0f;
        // ためている間は動けない
        savedSpeed = Main.AllPlayerSpeed[Player.PlayerId];
        Main.AllPlayerSpeed[Player.PlayerId] = Main.MinSpeed;
        Player.MarkDirtySettings();
        // 結晶は押した場所に降る。ためている間にダミーを出し始める(出るまで少し時間がかかる)
        anchor = Player.GetTruePosition();
        crystal?.Despawn();
        crystal = CustomNetObject.Create(CrystalSprite, DummyPos(0f), CustomNetObject.ColorWhite);
        Logger.Info($"{Player.GetNameWithRole()} : 氷の結晶をため始めた(残り {usesLeft} 回)", nameof(Blizzard));
        Utils.NotifyRoles(SpecifySeer: Player);
        return false; // 透明にはならない
    }

    private void Begin()
    {
        charging = false;
        RestoreSpeed();
        active = true;
        timer = 0f;
        moveTimer = 0f;
        touching.Clear();
        Logger.Info($"{Player.GetNameWithRole()} : 氷の結晶を降らせた", nameof(Blizzard));
        blinded.Clear();
        UpdateBlinded();
        Utils.NotifyRoles(ForceLoop: true);
    }

    /// <summary>ためている途中で止める(会議・死亡)。使った回数は戻す</summary>
    private void CancelCharge()
    {
        if (!charging) return;
        charging = false;
        usesLeft++;
        RestoreSpeed();
        DespawnCrystal();
        Logger.Info($"{Player?.GetNameWithRole()} : 氷の結晶をためている途中でキャンセル", nameof(Blizzard));
    }

    /// <summary>結晶を消す。視界と速さを戻す</summary>
    private void Stop(bool resetCooldown)
    {
        CancelCharge();
        if (!active) return;
        active = false;
        DespawnCrystal();
        if (Player != null && resetCooldown && Player.IsAlive() && usesLeft > 0) Player.RpcResetAbilityCooldown();
        Logger.Info($"{Player?.GetNameWithRole()} : 氷の結晶が消えた", nameof(Blizzard));
        if (!AmongUsClient.Instance.AmHost) return;
        // 視界を戻す
        foreach (var id in blinded.ToArray()) Utils.GetPlayerById(id)?.MarkDirtySettings();
        blinded.Clear();
        touching.Clear();
        if (!GameStates.IsMeeting && MeetingHud.Instance == null) Utils.NotifyRoles(SpecifySeer: Player);
    }

    private void RestoreSpeed()
    {
        if (Player == null) return;
        Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed > 0 ? savedSpeed : Main.NormalOptions.PlayerSpeedMod;
        if (AmongUsClient.Instance.AmHost) Player.MarkDirtySettings();
    }

    private void DespawnCrystal()
    {
        crystal?.Despawn();
        crystal = null;
    }

    private float Fallen => Mathf.Min(timer * FallSpeed, MaxFall);
    /// <summary>結晶の真ん中の位置(ゲームの中。当たり判定・視界に使う)</summary>
    private Vector2 CrystalPos => anchor + new Vector2(0f, StartHeight - Fallen);
    /// <summary>落ちた距離が fallen の時のダミーの位置</summary>
    private Vector2 DummyPos(float fallen) => anchor + new Vector2(0f, StartHeight - fallen + DummyOffsetY);

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (AmongUsClient.Instance.AmHost)
        {
            if (KillCooltimer > 0f && Player.IsAlive())
            {
                KillCooltimer -= Time.fixedDeltaTime;
            }
        }
        if (!AmongUsClient.Instance.AmHost || (!active && !charging)) return;
        if (!Player.IsAlive() || !GameStates.IsInTask || GameStates.IsMeeting || MeetingHud.Instance != null)
        {
            Stop(false);
            return;
        }
        if (charging)
        {
            chargeTimer += Time.fixedDeltaTime;
            var charge = OptionChargeTime.GetFloat();
            // ダミーが映るまで待つ(会議の直後などはすぐに出せない)。見えない結晶で倒さないように
            bool dummyReady = crystal == null || crystal.IsLive || crystal.IsGone;
            if (chargeTimer >= charge && (dummyReady || chargeTimer >= charge + MaxWaitForDummy)) Begin();
            return;
        }
        timer += Time.fixedDeltaTime;
        if (timer >= OptionLifetime.GetFloat())
        {
            Stop(true);
            return;
        }
        HitCheck();
        UpdateBlinded();
        // 結晶が落ちていくように、ダミーを少しずつ下へ動かす(結晶が止まった後は動かさない)
        moveTimer += Time.fixedDeltaTime;
        if (moveTimer >= MoveInterval && timer * FallSpeed <= MaxFall + FallSpeed * MoveInterval)
        {
            moveTimer = 0f;
            crystal?.MoveTo(DummyPos(Fallen));
        }
    }
    public void OnMurderPlayerAsKilller(MurderInfo info)
    {
        KillCooltimer = Options.DefaultKillCooldown;
    }
    /// <summary>結晶の近くにいる人を数え直し、入った人・出た人の視界を送り直す</summary>
    private void UpdateBlinded()
    {
        var pos = CrystalPos;
        foreach (var pc in Main.AllPlayerControls)
        {
            if (pc == null || pc.PlayerId == Player.PlayerId || CustomNetObject.Is(pc)) continue;
            bool near = pc.IsAlive() && Vector2.Distance(pc.GetTruePosition(), pos) <= OptionVisionRadius.GetFloat();
            if (near ? blinded.Add(pc.PlayerId) : blinded.Remove(pc.PlayerId)) pc.MarkDirtySettings();
        }
    }

    /// <summary>結晶に設定の秒数続けて触れた人を倒す(離れると数え直し)</summary>
    private void HitCheck()
    {
        var pos = CrystalPos;
        foreach (var target in Main.AllAlivePlayerControls.ToArray())
        {
            if (target == null || target.PlayerId == Player.PlayerId || CustomNetObject.Is(target)) continue;
            if (target.GetCustomRole().GetCustomRoleTypes() == CustomRoleTypes.Impostor) continue;
            if (target.inVent || Vector2.Distance(target.GetTruePosition(), pos) > HitRadius)
            {
                touching.Remove(target.PlayerId);
                continue;
            }
            // 期間限定(クリスマス): ラバーズは爆破でしか死なない
            if (Christmas.LoversBombOnly && Christmas.IsProtectedLover(target)) continue;
            touching.TryGetValue(target.PlayerId, out var t);
            t += Time.fixedDeltaTime;
            touching[target.PlayerId] = t;
            if (t < OptionTouchTime.GetFloat()) continue;
            touching.Remove(target.PlayerId);

            PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Frozen;
            target.SetRealKiller(Player);
            target.RpcMurderPlayer(target);
            Player.KillFlash();
            Logger.Info($"{Player.GetNameWithRole()} の氷の結晶が {target.GetNameWithRole()} に当たった", nameof(Blizzard));
        }
    }

    /// <summary>結晶の近くにいる人の視界を極端に狭くする(PlayerGameOptionsSender から呼ぶ)</summary>
    public static void ApplyBlizzardVision(PlayerControl player, IGameOptions opt)
    {
        if (player == null || !player.IsAlive()) return;
        if (!Instances.Any(b => b.active && b.blinded.Contains(player.PlayerId))) return;
        var vision = OptionVision.GetFloat();
        opt.SetFloat(FloatOptionNames.CrewLightMod, vision);
        opt.SetFloat(FloatOptionNames.ImpostorLightMod, vision);
    }

    public override void OnStartMeeting() => Stop(false);
    public override void OnMurderPlayerAsTarget(MurderInfo info) => Stop(false);

    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(usesLeft > 0 ? new Color32(191, 244, 255, 255) : Color.gray, $"({usesLeft})");
    public override string GetAbilityButtonText() => "ブリザード";
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || !charging || seer == null || seer.PlayerId != Player.PlayerId || (seen != null && seen.PlayerId != Player.PlayerId)) return "";
        return Utils.ColorString(new Color32(191, 244, 255, 255), "氷の結晶をためている…");
    }
}
