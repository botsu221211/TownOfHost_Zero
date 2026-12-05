using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Modules;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// ブリザード / Blizzard (TOH_Zero)
/// 「すべてを白銀の世界に沈めてあげよう」
/// ・ファントムのボタンを押すと、ためる時間(設定)の後に、どでかい氷の結晶が降る。結晶は頭の上からゆっくり下へ落ちていく
///   結晶に設定の秒数触れ続けた人は死ぬ(インポスターには当たらない)。ためている間と結晶が出ている間、ブリザードはその場から動けない
/// ・結晶の近くにいる人は、視界が極端に狭くなる(ブリザード本人はならない)
/// 画像は送れないので、波動砲と同じように、ブリザードの名前を巨大な文字(結晶)に置き換えて見せている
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

    private static readonly List<Blizzard> Instances = new();
    /// <summary>結晶が出ているブリザードがいるか(名前を全員分送り直す・視界を狭める)</summary>
    public static bool AnyActive => Instances.Any(b => b.active);

    // ───── 結晶の動き(ゲームの中の距離) ─────
    /// <summary>落ちる速さ(1 秒あたり)。ゆっくり</summary>
    private const float FallSpeed = 0.6f;
    /// <summary>落ちる距離の上限(これより下には行かず、消えるまでそこに留まる)</summary>
    private const float MaxFall = 8f;
    /// <summary>結晶が出る高さ(足元から)</summary>
    private const float StartHeight = 2.5f;
    /// <summary>結晶の当たり判定の半径(波動砲の★と同じくらいの大きさ)</summary>
    private const float HitRadius = 1.0f;

    // ───── 名前の文字とゲームの距離の対応(ゲームで見ながら調整する値) ─────
    /// <summary>名前の文字 1em がゲームの中で何マスか</summary>
    private const float EmToWorld = 0.25f;
    /// <summary>名前が足元からどれだけ上にあるか</summary>
    private const float NameHeight = 0.75f;
    /// <summary>名前を送り直す間隔(秒)。結晶が動いて見える細かさ</summary>
    private const float NameInterval = 0.25f;

    private int usesLeft;
    private bool active;
    /// <summary>ボタンを押してから結晶が出るまでの、ためている間</summary>
    private bool charging;
    private float chargeTimer;
    /// <summary>人 → 結晶に続けて触れている秒数</summary>
    private readonly Dictionary<byte, float> touching = new();
    private float timer;
    private float nameTimer;
    private float savedSpeed;
    /// <summary>今、結晶の近くで視界が狭くなっている人</summary>
    private readonly HashSet<byte> blinded = new();

    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    public override bool CanUseAbilityButton() => Player.IsAlive() && usesLeft > 0;

    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルクールは変えない
        if (!AmongUsClient.Instance.AmHost) return false;
        if (active || charging || usesLeft <= 0 || !Player.IsAlive()) return false;
        usesLeft--;
        // ためている間と結晶が出ている間は動けない(結晶をその場に降らせる)
        savedSpeed = Main.AllPlayerSpeed[Player.PlayerId];
        Main.AllPlayerSpeed[Player.PlayerId] = Main.MinSpeed;
        Player.MarkDirtySettings();
        charging = true;
        chargeTimer = 0f;
        Logger.Info($"{Player.GetNameWithRole()} : 氷の結晶をため始めた(残り {usesLeft} 回)", nameof(Blizzard));
        Utils.NotifyRoles(SpecifySeer: Player);
        if (OptionChargeTime.GetFloat() <= 0f) Begin();
        return false; // 透明にはならない
    }

    private void Begin()
    {
        charging = false;
        active = true;
        timer = 0f;
        nameTimer = 0f;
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
        if (Player != null)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed > 0 ? savedSpeed : Main.NormalOptions.PlayerSpeedMod;
            if (AmongUsClient.Instance.AmHost) Player.MarkDirtySettings();
        }
        Logger.Info($"{Player?.GetNameWithRole()} : 氷の結晶をためている途中でキャンセル", nameof(Blizzard));
    }

    /// <summary>結晶を消す。視界と速さを戻す</summary>
    private void Stop(bool resetCooldown)
    {
        CancelCharge();
        if (!active) return;
        active = false;
        if (Player != null)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed > 0 ? savedSpeed : Main.NormalOptions.PlayerSpeedMod;
            if (resetCooldown && Player.IsAlive() && usesLeft > 0) Player.RpcResetAbilityCooldown();
        }
        Logger.Info($"{Player?.GetNameWithRole()} : 氷の結晶が消えた", nameof(Blizzard));
        if (!AmongUsClient.Instance.AmHost) return;
        Player?.MarkDirtySettings();
        // 視界を戻す
        foreach (var id in blinded.ToArray()) Utils.GetPlayerById(id)?.MarkDirtySettings();
        blinded.Clear();
        touching.Clear();
        if (!GameStates.IsMeeting && MeetingHud.Instance == null) Utils.NotifyRoles(ForceLoop: true);
    }

    private float Fallen => Mathf.Min(timer * FallSpeed, MaxFall);
    /// <summary>結晶の真ん中の位置(ゲームの中)</summary>
    private Vector2 CrystalPos => Player.GetTruePosition() + new Vector2(0f, StartHeight - Fallen);

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || (!active && !charging)) return;
        if (!Player.IsAlive() || !GameStates.IsInTask || GameStates.IsMeeting || MeetingHud.Instance != null)
        {
            Stop(false);
            return;
        }
        if (charging)
        {
            chargeTimer += Time.fixedDeltaTime;
            if (chargeTimer >= OptionChargeTime.GetFloat()) Begin();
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
        // 結晶が落ちていくように、ブリザードの名前を少しずつ送り直す(結晶が止まった後は送らない)
        nameTimer += Time.fixedDeltaTime;
        if (nameTimer >= NameInterval && timer * FallSpeed <= MaxFall + FallSpeed * NameInterval)
        {
            nameTimer = 0f;
            var name = BuildName();
            foreach (var seer in Main.AllPlayerControls)
            {
                if (seer == null || CustomNetObject.Is(seer)) continue;
                Player.RpcSetNamePrivate(name, true, seer);
            }
        }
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

    /// <summary>名前の代わりに出す結晶(名前の位置から、結晶の高さまで上下にずらす)</summary>
    private string BuildName()
    {
        float em = (StartHeight - Fallen - NameHeight) / EmToWorld;
        return $"<voffset={em:F2}em><size=800%><color=#bff4ff>＊</color></size></voffset>";
    }

    /// <summary>seer の画面での target の名前を結晶にするか(Utils.NotifyRoles から呼ぶ)</summary>
    public static bool TryGetName(PlayerControl target, bool isForMeeting, out string name)
    {
        name = null;
        if (isForMeeting || target == null) return false;
        var b = Instances.FirstOrDefault(x => x.active && x.Player != null && x.Player.PlayerId == target.PlayerId);
        if (b == null) return false;
        name = b.BuildName();
        return true;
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
