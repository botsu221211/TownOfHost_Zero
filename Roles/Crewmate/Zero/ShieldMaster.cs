using System.Collections.Generic;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// シールドマスター / Shield Master (TOH_Zero・武器系)
/// 「私にその手は通じないぞ」
/// ・ペットを撫でると、向いている方 (最後に歩いた向き) にシールドを構える。構えている間は全員にシールドが見える
/// ・構えている間は、真後ろからのキル以外をガードして、キラーを押し返す。ガードしたことは本人には分からない
/// ・ガードできる回数 (耐久) を使い切ると、もう構えられない
/// ・設定で、構えている間は動けない・ガードした時にキラーのキルクールをリセット
/// </summary>
public sealed class ShieldMaster : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(ShieldMaster),
            player => new ShieldMaster(player),
            CustomRoles.ShieldMaster,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3100,
            SetupOptionItem,
            "シールドマスター",
            "#5aa8e6"
        );
    public ShieldMaster(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        durability = OptionDurability.GetInt();
        facing = Vector2.right;
    }

    private static OptionItem OptionCooldown, OptionDuration, OptionCantMove, OptionDurability, OptionPushDistance, OptionResetKillerCooldown;
    enum OptionName
    {
        ShieldMasterCooldown,
        ShieldMasterDuration,
        ShieldMasterCantMove,
        ShieldMasterDurability,
        ShieldMasterPushDistance,
        ShieldMasterResetKillerCooldown,
    }
    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.ShieldMasterCooldown, new(0f, 180f, 0.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionDuration = FloatOptionItem.Create(RoleInfo, 11, OptionName.ShieldMasterDuration, new(0.5f, 60f, 0.5f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCantMove = BooleanOptionItem.Create(RoleInfo, 12, OptionName.ShieldMasterCantMove, false, false);
        OptionDurability = IntegerOptionItem.Create(RoleInfo, 13, OptionName.ShieldMasterDurability, new(1, 10, 1), 2, false)
            .SetValueFormat(OptionFormat.Times);
        OptionPushDistance = FloatOptionItem.Create(RoleInfo, 14, OptionName.ShieldMasterPushDistance, new(0f, 5f, 0.5f), 0.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionResetKillerCooldown = BooleanOptionItem.Create(RoleInfo, 15, OptionName.ShieldMasterResetKillerCooldown, true, false);
    }

    /// <summary>あと何回ガードできるか</summary>
    private int durability;
    /// <summary>シールドを閉じる時刻 (0 = 構えていない)</summary>
    private float shieldUntil;
    private bool ShieldUp => shieldUntil > 0f;
    private Vector2 facing;
    private Vector2 lastPos;
    private float lastPosAt;
    /// <summary>動けなくする前の速さ (動けなくしていない時は null)</summary>
    private float? savedSpeed;
    /// <summary>真後ろとみなす角度 (後ろの真ん中から左右にこの角度まで)。cos(45°)</summary>
    private const float BehindCos = 0.7071f;

    // ───── ペット ─────
    public override bool UsePetAbility => Player.IsAlive();
    // 構えた直後に読まれるので、構えている時間の後からクールを数える。
    // 耐久が 0 になっても、本人に分からないよう、クールの表示はそのまま (撫でても構えられないだけ)
    public override float PetCooldown => OptionCooldown.GetFloat() + (ShieldUp ? OptionDuration.GetFloat() : 0f);
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || ShieldUp) return;
        if (durability <= 0)
        {
            Logger.Info($"{Player.GetNameWithRole()} : 耐久が 0 なので構えられない", nameof(ShieldMaster));
            return;
        }
        shieldUntil = Time.time + OptionDuration.GetFloat();
        if (OptionCantMove.GetBool()) Freeze(true);
        ShowOnVentButton();
        Logger.Info($"{Player.GetNameWithRole()} : シールドを構えた (耐久 {durability})", nameof(ShieldMaster));
    }

    private void CloseShield(string why)
    {
        if (!ShieldUp) return;
        shieldUntil = 0f;
        Freeze(false);
        if (Player.IsAlive() && GameStates.IsInTask) ShowOnVentButton();
        Logger.Info($"{Player.GetNameWithRole()} : シールドを閉じた ({why})", nameof(ShieldMaster));
    }

    private void Freeze(bool on)
    {
        if (on && savedSpeed == null)
        {
            savedSpeed = Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var v) ? v : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);
            Main.AllPlayerSpeed[Player.PlayerId] = Main.MinSpeed;
            Player.MarkDirtySettings();
        }
        else if (!on && savedSpeed is float s)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = s;
            savedSpeed = null;
            Player.MarkDirtySettings();
        }
    }

    // ───── ベントのボタン (使えない。構えている間は残り時間、閉じた後はクールを数えて見せる) ─────
    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.EngineerCooldown = ShieldUp ? OptionDuration.GetFloat() : OptionCooldown.GetFloat();
        AURoleOptions.EngineerInVentMaxTime = 1f;
    }
    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => false;
    /// <summary>今のクール (構えている時間かクール) を送って、ボタンの数字を数え直す。ペットのクールも同じに数え直される</summary>
    private void ShowOnVentButton()
    {
        Player.SyncSettings();
        Player.RpcResetAbilityCooldown();
    }

    // ───── ガード ─────
    public override bool OnCheckMurderAsTarget(MurderInfo info)
    {
        var (killer, target) = info.AttemptTuple;
        if (!ShieldUp || info.IsSuicide || killer == null || target.PlayerId != Player.PlayerId) return true;
        var toKiller = killer.GetTruePosition() - Player.GetTruePosition();
        var dir = toKiller.sqrMagnitude > 0.0001f ? toKiller.normalized : facing;
        // 真後ろからはガードできない
        if (Vector2.Dot(facing, dir) <= -BehindCos)
        {
            Logger.Info($"{killer.GetNameWithRole()} に真後ろからキルされた (ガードできない)", nameof(ShieldMaster));
            return true;
        }
        durability--;
        Logger.Info($"{killer.GetNameWithRole()} のキルをガードした (耐久 残り {durability})", nameof(ShieldMaster));
        info.CanKill = false;
        // 自覚していないタナトフォビアは押し返さない(自分がキルしようとしたと分かってしまう)
        if (!Impostor.Thanatophobia.IsHidden(killer)) PushBack(killer, dir, OptionPushDistance.GetFloat());
        if (OptionResetKillerCooldown.GetBool()) killer.SetKillCooldown();
        if (durability <= 0) CloseShield("耐久が 0");
        return false;
    }

    private static void PushBack(PlayerControl target, Vector2 dir, float dist)
    {
        if (dist <= 0f || target == null || !target.IsAlive() || target.inVent || target.inMovingPlat || target.onLadder) return;
        var from = target.GetTruePosition();
        var go = 0f;
        for (var d = 0.1f; d <= dist + 0.001f; d += 0.1f)
        {
            if (PhysicsHelpers.AnyNonTriggersBetween(from, dir, d + 0.35f, Constants.ShipAndObjectsMask)) break;
            go = d;
        }
        if (go > 0f) RandomSpawn.TP(target.NetTransform, (Vector2)target.transform.position + dir * go);
    }

    // ───── 毎フレーム ─────
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        var now = Time.time;
        if (!Player.IsAlive()) CloseShield("死亡");
        else if (ShieldUp && now >= shieldUntil) CloseShield("時間切れ");
        // 向き = 最後に歩いた向き
        if (Player.IsAlive() && now - lastPosAt >= 0.05f)
        {
            var pos = Player.GetTruePosition();
            var d = pos - lastPos;
            if (lastPosAt > 0f && d.sqrMagnitude > 0.0006f && d.sqrMagnitude < 4f) facing = d.normalized;
            lastPos = pos;
            lastPosAt = now;
        }
        TickShield(now);
    }
    public override void OnStartMeeting() => CloseShield("会議");
    public override void AfterMeetingTasks() => sentKey = -2;

    // ───── 見た目 (名前の文字で描くシールド。全員に見える・16 方向) ─────
    /// <summary>向き (0 = 右、反時計回りに 22.5 度ずつ 16 方向)</summary>
    private int dirIndex;
    private int sentKey = -2;
    private float sentAt;
    private bool Visible => ShieldUp && Player != null && Player.IsAlive()
        && !(Utils.IsActive(SystemTypes.Comms) && Options.CommsCamouflage.GetBool());

    private void TickShield(float now)
    {
        // 境目で行ったり来たりしないよう、今の向きから 14 度より離れた時だけ向きを変える
        var angle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
        if (Mathf.Abs(Mathf.DeltaAngle(angle, dirIndex * 22.5f)) > 14f)
            dirIndex = ((Mathf.RoundToInt(angle / 22.5f) % 16) + 16) % 16;
        var key = Visible ? dirIndex : -1;
        if (key == sentKey || now - sentAt < 0.15f) return;
        sentKey = key;
        sentAt = now;
        Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: Player);
    }

    private static readonly Dictionary<(int, int), string> Sprites = new();
    /// <summary>
    /// シールドの絵: 金の縁の付いたカイトシールド (上が四角・下がとがる)。青い面に白い十字と金の飾り鋲、左上につや。
    /// 体の前 (向いている方) に置いて、向いている方へ少し傾ける。上下の向きでは体に重ならないよう少し小さく
    /// </summary>
    private static string Sprite(int dir, float drop)
    {
        var key = (dir, Mathf.RoundToInt(drop * 10f));
        if (Sprites.TryGetValue(key, out var cached)) return cached;
        var rad = dir * 22.5f * Mathf.Deg2Rad;
        var d = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        var scale = 1.15f * (1f - 0.2f * Mathf.Abs(d.y)); // 少し大きめ (2026-12-16)
        var cx = d.x * 2.25f;
        var cy = Modules.NameArt.Body - drop + d.y * 2.0f - 0.2f;
        var tilt = -d.x * 18f;   // 向いている方へ傾ける (度)
        var rot = Quaternion.Euler(0f, 0f, tilt);
        var b = new Modules.NameArt.Builder();
        void P(string g, string c, float size, float x, float y, float r = 0f)
        {
            var o = rot * new Vector3(x * scale, y * scale, 0f);
            b.Put(g, c, size * scale, cx + o.x, cy + o.y, r + tilt);
        }
        const string Rim = "#a7741f", RimLight = "#f2c14e", Face = "#1f4fa8", FaceLight = "#3b7be0", Cross = "#eef4ff", Shine = "#fff6";
        // 縁 (濃い金 → 明るい金で 2 重)
        P("■", Rim, 1.62f, 0f, 0.42f);
        P("▼", Rim, 1.7f, 0f, -0.78f);
        P("■", RimLight, 1.46f, 0f, 0.42f);
        P("▼", RimLight, 1.52f, 0f, -0.7f);
        // 面 (下が濃く上が明るい)
        P("■", Face, 1.26f, 0f, 0.4f);
        P("▼", Face, 1.3f, 0f, -0.6f);
        P("■", FaceLight, 0.9f, -0.12f, 0.55f);
        // 白い十字と真ん中の金の鋲
        P("━", Cross, 1.0f, 0f, 0.38f);
        P("━", Cross, 1.25f, 0f, 0.1f, 90f);
        P("●", RimLight, 0.42f, 0f, 0.38f);
        // 左上のつや
        P("■", Shine, 0.3f, -0.42f, 0.86f, 45f);
        return Sprites[key] = b.Build();
    }

    public static bool IsShieldShown(PlayerControl target) => target?.GetRoleClass() is ShieldMaster m && m.Visible;
    /// <summary>NameArt.Decorate から: target がシールドを構えていれば、名前にシールドの絵を重ねる</summary>
    public static string WithShield(PlayerControl target, string name)
    {
        if (target == null || target.GetRoleClass() is not ShieldMaster m || !m.Visible) return name;
        return Sprite(m.dirIndex, Enforcer.ExtraDrop(name)) + "<line-height=0>\n</line-height>" + name;
    }
}
