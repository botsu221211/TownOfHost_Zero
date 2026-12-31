using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// クリーチャー / Creature (TOH_Zero・ディミアージュが作る。最初には配られず、設定画面にも出さない)
/// 「命令に従うのみ」
/// ・全陣営をキルできる (ディミアージュはキルできない)
/// ・ディミアージュが近くにいると視界が真っ暗になる
/// ・覚醒 (ディミアージュの命令): キルクールが覚醒中の値になり、足が速くなる。両手から 3 本の爪が出る。
///   覚醒中のキルは、爪で何度か角度を変えてワープしながら引っ掻き、死体を残さない。覚醒中は全員に役職が見える。
///   設定の回数キルすると覚醒が解ける
/// ・ディミアージュが死ぬか、役職が変わると死ぬ
/// 設定はディミアージュの設定の中にある
/// </summary>
public sealed class Creature : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Creature),
            player => new Creature(player),
            CustomRoles.Creature,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 3200,
            SetupOptionItem,
            "クリーチャー",
            "#b0303a",
            isDesyncImpostor: true,
            countType: CountTypes.Demiage
        );
    public Creature(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        masterId = byte.MaxValue;
        facingRight = true;
    }
    private static void SetupOptionItem()
    {
        // ディミアージュが作る役職なので、設定画面には出さない (最初に配られない)
        if (Options.CustomRoleSpawnChances.TryGetValue(CustomRoles.Creature, out var spawnOption))
            spawnOption.SetGameMode(CustomGameMode.HideMenu);
    }

    private byte masterId;
    public bool Awakened { get; private set; }
    private int killsLeft;
    private float? savedSpeed;
    private bool busy;
    private bool dark;
    private float checkAt;
    private bool facingRight;
    private Vector2 lastPos;
    private float lastPosAt;
    private int sentKey = -2;
    private float sentAt;

    private PlayerControl Master => masterId == byte.MaxValue ? null : Utils.GetPlayerById(masterId);

    // ───── 作る ─────
    /// <summary>target をディミアージュ demiage のクリーチャーにする (ジャッカルのサイドキックと同じやり方)</summary>
    public static void Make(PlayerControl demiage, PlayerControl target)
    {
        demiage.RpcProtectedMurderPlayer(target);
        foreach (var pc in Main.AllPlayerControls.Where(x => x != null && !x.Data.Disconnected && !CustomNetObject.Is(x)))
        {
            // クリーチャーの画面: 自分とディミアージュ陣営はインポスター (仲間は切れない)・ほかは科学者 (インポスターも分からない)
            var roleTypes = RoleTypes.Scientist;
            if (pc.PlayerId == target.PlayerId) roleTypes = RoleTypes.Impostor;
            else if (!pc.IsAlive()) roleTypes = RoleTypes.CrewmateGhost;
            else if (pc.GetCustomRole().GetRoleInfo()?.CountType == CountTypes.Demiage) roleTypes = RoleTypes.Impostor;
            else if (pc.GetCustomRole().GetRoleTypes() == RoleTypes.Noisemaker) roleTypes = RoleTypes.Noisemaker;
            if (target.PlayerId == PlayerControl.LocalPlayer.PlayerId) pc.StartCoroutine(pc.CoSetRole(roleTypes, true));
            else pc.RpcSetRoleDesync(roleTypes, target.GetClientId());
            if (pc.PlayerId == target.PlayerId) continue;

            // ほかの人の画面のクリーチャー: ディミアージュ陣営にはインポスター (創造の対象にならない)・ほかには科学者
            roleTypes = pc.GetCustomRole().GetRoleInfo()?.CountType == CountTypes.Demiage ? RoleTypes.Impostor : RoleTypes.Scientist;
            if (pc.PlayerId == PlayerControl.LocalPlayer.PlayerId) target.StartCoroutine(target.CoSetRole(roleTypes, true));
            else target.RpcSetRoleDesync(roleTypes, pc.GetClientId());
        }
        target.RpcSetCustomRole(CustomRoles.Creature);
        if (target.GetRoleClass() is Creature c) c.masterId = demiage.PlayerId;

        NameColorManager.Add(demiage.PlayerId, target.PlayerId, RoleInfo.RoleColorCode);
        NameColorManager.RemoveAll(target.PlayerId);
        NameColorManager.Add(target.PlayerId, demiage.PlayerId, Demiage.RoleInfo.RoleColorCode);
        target.SetKillCooldown(ForceProtect: true);
        PlayerGameOptionsSender.SetDirty(demiage.PlayerId);
        PlayerGameOptionsSender.SetDirty(target.PlayerId);
        Utils.NotifyRoles(SpecifySeer: demiage);
        Utils.NotifyRoles(SpecifySeer: target);
    }

    /// <summary>ディミアージュが死んだ時: クリーチャーも死ぬ</summary>
    public static void KillFollower(byte creatureId, bool isMeeting)
    {
        var c = creatureId == byte.MaxValue ? null : Utils.GetPlayerById(creatureId);
        if (c == null || !c.IsAlive() || !c.Is(CustomRoles.Creature)) return;
        Logger.Info($"{c.GetNameWithRole()} : ディミアージュが死んだので死亡", nameof(Creature));
        if (isMeeting) MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.FollowingSuicide, c.PlayerId);
        else
        {
            PlayerState.GetByPlayerId(c.PlayerId).DeathReason = CustomDeathReason.FollowingSuicide;
            c.RpcMurderPlayer(c);
        }
    }

    // ───── キル ─────
    public bool CanUseKillButton() => Player.IsAlive() && !busy;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => Demiage.OptionCreatureCanVent.GetBool();
    public float CalculateKillCooldown() => Awakened ? Demiage.OptionAwakenKillCooldown.GetFloat() : Demiage.OptionCreatureKillCooldown.GetFloat();

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        var target = info.AttemptTarget;
        if (target == null || target.PlayerId == masterId) { info.DoKill = false; return; }
        if (!Awakened) return;
        // 覚醒中: 爪で引っ掻いて、死体を残さずに倒す
        info.DoKill = false;
        if (busy) return;
        Scratch(target);
    }

    // ───── 覚醒 ─────
    public void Awaken()
    {
        if (Awakened || !Player.IsAlive()) return;
        Awakened = true;
        killsLeft = Demiage.OptionAwakenKills.GetInt();
        SetSpeed(true);
        Player.SetKillCooldown();
        Utils.NotifyRoles(ForceLoop: true);
    }
    private void EndAwaken()
    {
        if (!Awakened) return;
        Awakened = false;
        SetSpeed(false);
        Logger.Info($"{Player.GetNameWithRole()} : 覚醒が解けた", nameof(Creature));
        if (Player.IsAlive()) Player.SetKillCooldown();
        Utils.NotifyRoles(ForceLoop: true);
    }
    private void SetSpeed(bool fast)
    {
        if (fast && savedSpeed == null)
        {
            savedSpeed = Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var v) ? v : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);
            Main.AllPlayerSpeed[Player.PlayerId] = savedSpeed.Value * Demiage.OptionAwakenSpeed.GetFloat();
        }
        else if (!fast && savedSpeed is float s)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = s;
            savedSpeed = null;
        }
        Player.MarkDirtySettings();
    }

    /// <summary>覚醒中は、全員に役職が見える</summary>
    public override void OverrideDisplayRoleNameAsSeen(PlayerControl seer, bool isMeeting, ref bool enabled, ref string roleText)
    {
        if (Awakened && Player.IsAlive()) enabled = true;
    }

    // ───── 爪で引っ掻くキル (覚醒中) ─────
    // 体を止めて、相手のまわりを 3 回ワープしながら角度を変えて引っ掻く。最後の引っ掻きで相手が消える (死体なし)。全部で 1 秒くらい
    private const float ScratchStep = 0.24f, ScratchRadius = 0.85f;
    private static readonly float[] ScratchTurn = { 0f, 135f, -125f };
    /// <summary>引っ掻かれている人 → 引っ掻きの番号 (名前に爪痕を出す)</summary>
    private static readonly Dictionary<byte, int> scratched = new();

    private void Scratch(PlayerControl target)
    {
        busy = true;
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} を爪で引っ掻く", nameof(Creature));
        var frozen = new Dictionary<byte, float>();
        foreach (var p in new[] { Player, target })
        {
            frozen[p.PlayerId] = Main.AllPlayerSpeed.TryGetValue(p.PlayerId, out var v) ? v : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);
            Main.AllPlayerSpeed[p.PlayerId] = Main.MinSpeed;
            p.MarkDirtySettings();
        }
        var from = Player.GetTruePosition() - target.GetTruePosition();
        var baseAngle = from.sqrMagnitude > 0.0001f ? Mathf.Atan2(from.y, from.x) * Mathf.Rad2Deg : 0f;
        var tid = target.PlayerId;
        void Finish()
        {
            scratched.Remove(tid);
            foreach (var (id, speed) in frozen)
            {
                var p = Utils.GetPlayerById(id);
                if (p == null) continue;
                // 覚醒中の速さはクリーチャーの速さに戻す
                Main.AllPlayerSpeed[id] = speed;
                p.MarkDirtySettings();
            }
            busy = false;
            Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: target);
        }
        bool Broken() => !GameStates.IsInTask || GameStates.IsMeeting || !Player.IsAlive() || target == null || !target.IsAlive() || target.Data.Disconnected;

        for (var i = 0; i < ScratchTurn.Length; i++)
        {
            var step = i;
            _ = new LateTask(() =>
            {
                try
                {
                    if (!busy) return;
                    if (Broken()) { Finish(); return; }
                    // 相手のまわりの別の角度へワープして、そちらから引っ掻く
                    var a = (baseAngle + ScratchTurn[step]) * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var tp = target.GetTruePosition();
                    if (!PhysicsHelpers.AnyNonTriggersBetween(tp, dir, ScratchRadius + 0.3f, Constants.ShipAndObjectsMask))
                        RandomSpawn.TP(Player.NetTransform, (Vector2)target.transform.position + dir * ScratchRadius);
                    scratched[tid] = step;
                    Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: target);
                }
                catch (System.Exception ex) { Logger.Swallowed(ex); Finish(); }
            }, ScratchStep * step, "Creature.Scratch");
        }
        _ = new LateTask(() =>
        {
            try
            {
                if (!busy) return;
                if (Broken()) { Finish(); return; }
                Vanish(target);
                Finish();
                if (--killsLeft <= 0) EndAwaken();
                else Player.SetKillCooldown();
            }
            catch (System.Exception ex) { Logger.Swallowed(ex); Finish(); }
        }, ScratchStep * ScratchTurn.Length + 0.08f, "Creature.ScratchEnd");
    }

    /// <summary>死体を残さずに倒す (掃除屋と同じやり方)</summary>
    private void Vanish(PlayerControl target)
    {
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        target.SetRealKiller(Player);
        state.DeathReason = CustomDeathReason.Kill;
        state.SetDead();
        target.RpcSetRoleNormal(RoleTypes.CrewmateGhost);
        target.Exiled();
        target.RpcExileV3();
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} を爪で倒した (死体なし)", nameof(Creature));
        // キルの後と同じ道連れの処理
        Roles.AddOns.Common.Lovers.KillSuicide(target.PlayerId);
        Roles.Impostor.Janitor.KillSuicide(target.PlayerId);
        Roles.Unit.SignalAndCalling.OnPlayerDead(target.PlayerId, false);
        Reindeer.OnPlayerDead(target.PlayerId, false);
        Demiage.OnPlayerDead(target.PlayerId, false);
        Modules.DeathNotice.OnMurdered(target);
        Utils.NotifyRoles(ForceLoop: true);
    }

    // ───── 毎フレーム ─────
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return;
        var now = Time.time;
        // 向き (左右) = 最後に歩いた向き
        if (now - lastPosAt >= 0.05f)
        {
            var pos = Player.GetTruePosition();
            var d = pos - lastPos;
            if (lastPosAt > 0f && Mathf.Abs(d.x) > 0.02f && d.sqrMagnitude < 4f) facingRight = d.x > 0f;
            lastPos = pos;
            lastPosAt = now;
        }
        // 爪の見た目 (覚醒中・向きが変わった時だけ送り直す)
        var key = Awakened && !(Utils.IsActive(SystemTypes.Comms) && Options.CommsCamouflage.GetBool()) ? (facingRight ? 1 : 0) : -1;
        if (key != sentKey && now - sentAt >= 0.15f)
        {
            sentKey = key;
            sentAt = now;
            Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: Player);
        }
        if (now < checkAt) return;
        checkAt = now + 0.25f;
        // ディミアージュが死んだ・役職が変わった: 死ぬ
        var master = Master;
        if (master == null || !master.IsAlive() || !master.Is(CustomRoles.Demiage))
        {
            Logger.Info($"{Player.GetNameWithRole()} : ディミアージュがいなくなったので死亡", nameof(Creature));
            MyState.DeathReason = CustomDeathReason.FollowingSuicide;
            Player.RpcMurderPlayer(Player);
            return;
        }
        // ディミアージュが近い: 視界が真っ暗
        var near = Vector2.Distance(Player.GetTruePosition(), master.GetTruePosition()) < Demiage.DarkRange;
        if (near != dark)
        {
            dark = near;
            Player.MarkDirtySettings();
        }
    }
    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(true);
        if (dark) Demiage.Darken(opt);
    }
    public override void OnStartMeeting()
    {
        dark = false;
        sentKey = -2;
    }
    public override void OnDestroy()
    {
        if (savedSpeed is float s && Player != null) Main.AllPlayerSpeed[Player.PlayerId] = s;
        savedSpeed = null;
    }

    // ───── 見た目 (名前の文字で描く・全員に見える) ─────
    public static bool IsClawShown(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Creature c && c.Awakened && c.Player.IsAlive() && c.sentKey >= 0;
    public static bool IsScratched(PlayerControl pc) => pc != null && scratched.ContainsKey(pc.PlayerId);

    private static readonly Dictionary<(bool, int), string> clawSprites = new();
    /// <summary>
    /// 覚醒中の爪: 両手から 3 本ずつ、反った銀の刃 (「ノ」の字の曲がった線を刃にする。名前の長さの上限があるので 1 本 1 文字)。
    /// 前の手 (向いている方) は体から遠く大きく、後ろの手は体の後ろ寄りで低く小さく (左右で同じ位置にならないように)
    /// </summary>
    private static string ClawSprite(bool right, float drop)
    {
        var key = (right, Mathf.RoundToInt(drop * 10f));
        if (clawSprites.TryGetValue(key, out var s)) return s;
        var b = new NameArt.Builder();
        var y0 = NameArt.Body - drop;
        // 「ノ」の付け根 (右上の太い所) から先 (左下) への向き
        const float NoDir = 227f;
        void Hand(float hx, float hy, float scale, float baseAngle)
        {
            for (var i = -1; i <= 1; i++)
            {
                var ang = baseAngle + i * 24f;
                var rad = ang * Mathf.Deg2Rad;
                var c = new Vector2(hx, hy) + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * 0.6f * scale;
                b.Put("ノ", i == 0 ? "#f4f7ff" : "#d5dceb", 1.3f * scale, c.x, c.y, ang - NoDir);
            }
            b.Put("●", "#7a1020", 0.5f * scale, hx, hy); // 手のつけ根
        }
        if (right)
        {
            Hand(1.4f, y0 - 0.05f, 1.0f, 10f);     // 前の手
            Hand(-0.7f, y0 - 0.7f, 0.78f, 200f);   // 後ろの手
        }
        else
        {
            Hand(-1.4f, y0 - 0.05f, 1.0f, 170f);
            Hand(0.7f, y0 - 0.7f, 0.78f, -20f);
        }
        return clawSprites[key] = b.Build();
    }

    private static readonly Dictionary<(int, int), string> scratchSprites = new();
    /// <summary>引っ掻きの爪痕: 赤い 3 本の線 (白い芯)。引っ掻くたびに角度を変える</summary>
    private static string ScratchSprite(int step, float drop)
    {
        var key = (step, Mathf.RoundToInt(drop * 10f));
        if (scratchSprites.TryGetValue(key, out var s)) return s;
        var b = new NameArt.Builder();
        var y0 = NameArt.Body - drop + 0.2f;
        var ang = step switch { 0 => -35f, 1 => 40f, _ => -80f };
        var rad = (ang + 90f) * Mathf.Deg2Rad;
        var perp = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        for (var i = -1; i <= 1; i++)
        {
            var c = new Vector2(0f, y0) + perp * i * 0.45f;
            b.Put("━", "#ff1f3d", 2.2f, c.x, c.y, ang);
            b.Put("━", "#ffe3e8", 1.6f, c.x, c.y, ang);
        }
        return scratchSprites[key] = b.Build();
    }

    /// <summary>NameArt.Decorate から: 爪 (覚醒中のクリーチャー) と爪痕 (引っ掻かれている人)</summary>
    public static string WithArt(PlayerControl target, string name)
    {
        if (target == null) return name;
        if (target.GetRoleClass() is Creature c && IsClawShown(target))
            name = ClawSprite(c.facingRight, Roles.Crewmate.Enforcer.ExtraDrop(name)) + "<line-height=0>\n</line-height>" + name;
        if (scratched.TryGetValue(target.PlayerId, out var step))
            name = ScratchSprite(step, Roles.Crewmate.Enforcer.ExtraDrop(name)) + "<line-height=0>\n</line-height>" + name;
        return name;
    }
}
