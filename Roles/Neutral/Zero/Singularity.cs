using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// 特異点 / Singularity (TOH_Zero・ネタ役・エンジニア置き換えのニュートラル)
/// 「全てはその点に収束する」
/// ・クールが明けた状態でペットを撫でると「収束」(1 試合 1 回)。自分は動けなくなり、範囲の中の人が自分へ引き寄せられる
///   (範囲は 1 倍で半径 3。エアシップの金庫よりちょっと広いくらい)。引き寄せの途中で範囲に入った人も捕まる
/// ・発動から決めた秒数がたつと、自分と引き寄せた人が死ぬ。その時にゲームが終わったら、特異点がその勝利を乗っ取る (単独勝利)
/// ・引き寄せの途中で自分が死ぬか、会議が始まると、引き寄せは取り消し (収束はもう使えない)
/// ・壁の向こうから引き寄せる時は、壁を抜けずに中心へ吸い込む (壁の中に埋まらないように)
/// </summary>
public sealed class Singularity : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Singularity),
            player => new Singularity(player),
            CustomRoles.Singularity,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 3300,
            SetupOptionItem,
            "特異点",
            "#04C7B7"
        );
    public Singularity(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        CustomRoleManager.SuffixOthers.Add(GetSuffixOthers);
    }

    private static OptionItem OptionCooldown, OptionRange, OptionDuration, OptionSpeed;
    enum OptionName
    {
        SingularityCooldown,
        SingularityRange,
        SingularityDuration,
        SingularitySpeed,
    }
    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.SingularityCooldown, new(0f, 255f, 0.5f), 45f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRange = FloatOptionItem.Create(RoleInfo, 11, OptionName.SingularityRange, new(0.1f, 3f, 0.1f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionDuration = FloatOptionItem.Create(RoleInfo, 12, OptionName.SingularityDuration, new(0f, 30f, 0.5f), 7.5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSpeed = IntegerOptionItem.Create(RoleInfo, 13, OptionName.SingularitySpeed, new(1, 10, 1), 5, false);
    }

    /// <summary>範囲 1 倍の半径</summary>
    private const float BaseRadius = 3f;
    /// <summary>引き寄せ速度 1 あたりの速さ (マス/秒)。5 で 3 マス/秒 (歩くより少し速い)</summary>
    private const float SpeedUnit = 0.6f;
    /// <summary>位置を送る間隔 (送りすぎで切断されないように)</summary>
    private const float SnapGap = 0.15f;
    /// <summary>収束で死んでから、この秒数の間にゲームが終わったら勝利を乗っ取る</summary>
    private const float WinWindow = 3f;

    private enum State { Ready, Pulling, Done }
    private State state = State.Ready;
    private Vector2 center;
    private float startedAt;
    private float lastSnapAt;
    private float speedDelta;
    private readonly HashSet<byte> pulled = new();
    /// <summary>収束が終わった時刻 (勝利の乗っ取り用)</summary>
    private float convergedAt = -100f;
    /// <summary>黒い穴の絵 (全員に見える)</summary>
    private CustomNetObject art;
    private int shownSeconds;

    public override bool UsePetAbility => true;
    public override float PetCooldown => state == State.Ready ? OptionCooldown.GetFloat() : PetAbility.Unusable;

    public override void OnPet()
    {
        if (state != State.Ready || !Player.IsAlive() || !GameStates.IsInTask || Player.inVent) { PetAbility.KeepCooldown = true; return; }
        state = State.Pulling;
        center = Player.GetTruePosition();
        startedAt = Time.time;
        lastSnapAt = 0f;
        pulled.Clear();
        // 自分は動けなくする
        if (Main.AllPlayerSpeed.TryGetValue(Player.PlayerId, out var cur))
        {
            Main.AllPlayerSpeed[Player.PlayerId] = Main.MinSpeed;
            speedDelta = Main.MinSpeed - cur;
            Player.MarkDirtySettings();
        }
        CatchInRange();
        shownSeconds = SecondsLeft;
        art = Modules.SkillArt.Play("特異点", center, OptionDuration.GetFloat(), p => Modules.SkillArt.BlackHole(Radius, p));
        Logger.Info($"{Player.GetNameWithRole()} : 収束を発動 (範囲 {Radius:0.0}・{OptionDuration.GetFloat()}秒・捕まえた {pulled.Count}人)", nameof(Singularity));
        foreach (var pc in Main.AllAlivePlayerControls)
            if (!CustomNetObject.Is(pc) && Vector2.Distance(center, pc.GetTruePosition()) <= Radius + 2f) pc.KillFlash();
        Utils.NotifyRoles();
    }

    private float Radius => BaseRadius * OptionRange.GetFloat();

    private void CatchInRange()
    {
        foreach (var pc in Main.AllAlivePlayerControls)
            if (pc.PlayerId != Player.PlayerId && !CustomNetObject.Is(pc) && !pc.inVent
                && Vector2.Distance(center, pc.GetTruePosition()) <= Radius)
                pulled.Add(pc.PlayerId);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || state != State.Pulling) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || !Player.IsAlive()) { Cancel("取り消し"); return; }
        var now = Time.time;
        if (now - startedAt >= OptionDuration.GetFloat()) { Converge(); return; }
        if (now - lastSnapAt < SnapGap) return;
        var dt = lastSnapAt <= 0f ? SnapGap : now - lastSnapAt;
        lastSnapAt = now;
        CatchInRange();
        UpdateCountdown();
        var step = OptionSpeed.GetInt() * SpeedUnit * dt;
        foreach (var id in pulled)
        {
            var pc = Utils.GetPlayerById(id);
            if (pc == null || !pc.IsAlive() || pc.inVent || pc.onLadder || pc.inMovingPlat) continue;
            var pos = pc.GetTruePosition();
            var toCenter = center - pos;
            var dist = toCenter.magnitude;
            if (dist <= 0.05f) continue;
            var move = Mathf.Min(step, dist);
            var dir = toCenter / dist;
            // 壁があったら、壁を抜けずに中心へ吸い込む
            var next = PhysicsHelpers.AnyNonTriggersBetween(pos, dir, move, Constants.ShipAndObjectsMask) ? center : pos + dir * move;
            pc.RpcSnapTo(next);
        }
    }

    /// <summary>時間切れ: 自分と引き寄せた人が死ぬ</summary>
    private void Converge()
    {
        var victims = pulled.Select(Utils.GetPlayerById).Where(p => p != null && p.IsAlive()).ToList();
        Logger.Info($"{Player.GetNameWithRole()} : 収束 ({victims.Count}人を巻き込んだ)", nameof(Singularity));
        RestoreSpeed();
        art?.Despawn();
        state = State.Done;
        convergedAt = Time.time;
        foreach (var pc in victims)
        {
            PlayerState.GetByPlayerId(pc.PlayerId).DeathReason = CustomDeathReason.Absorbed;
            pc.SetRealKiller(Player);
            pc.RpcMurderPlayer(pc);
        }
        if (Player.IsAlive())
        {
            MyState.DeathReason = CustomDeathReason.Absorbed;
            Player.RpcMurderPlayer(Player);
        }
        pulled.Clear();
        Utils.NotifyRoles();
    }

    private void Cancel(string why)
    {
        Logger.Info($"{Player.GetNameWithRole()} : 収束を{why} (自分が死んだ・会議)", nameof(Singularity));
        RestoreSpeed();
        art?.Despawn();
        state = State.Done;
        pulled.Clear();
        Utils.NotifyRoles();
    }

    private void RestoreSpeed()
    {
        if (speedDelta != 0f && Main.AllPlayerSpeed.ContainsKey(Player.PlayerId))
        {
            Main.AllPlayerSpeed[Player.PlayerId] -= speedDelta;
            Player.MarkDirtySettings();
        }
        speedDelta = 0f;
    }

    public override void OnStartMeeting()
    {
        if (state == State.Pulling) Cancel("会議で取り消し");
    }

    /// <summary>収束までの残り秒数 (本人と、引き寄せられている人の名前の下)</summary>
    private static string GetSuffixOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        if (isForMeeting || seer != seen) return "";
        foreach (var r in CustomRoleManager.AllActiveRoles.Values.OfType<Singularity>())
        {
            if (r.state != State.Pulling || r.Player == null || (seer.PlayerId != r.Player.PlayerId && !r.pulled.Contains(seer.PlayerId))) continue;
            return Utils.ColorString(RoleInfo.RoleColor, $"◉ 収束まで {r.SecondsLeft} 秒");
        }
        return "";
    }
    private int SecondsLeft => Mathf.Max(0, Mathf.CeilToInt(OptionDuration.GetFloat() - (Time.time - startedAt)));

    /// <summary>残り秒数が変わった時だけ、本人と引き寄せられている人の名前を送り直す</summary>
    private void UpdateCountdown()
    {
        if (SecondsLeft == shownSeconds) return;
        shownSeconds = SecondsLeft;
        Utils.NotifyRoles(SpecifySeer: Player);
        foreach (var id in pulled)
        {
            var pc = Utils.GetPlayerById(id);
            if (pc != null) Utils.NotifyRoles(SpecifySeer: pc);
        }
    }

    /// <summary>ほかの勝利でゲームが終わる時に呼ぶ。収束で死んだ直後なら、特異点の単独勝利にする</summary>
    public static bool CheckWinOnGameEnd()
    {
        var ids = CustomRoleManager.AllActiveRoles.Values.OfType<Singularity>()
            .Where(r => Time.time - r.convergedAt <= WinWindow)
            .Select(r => r.Player.PlayerId).ToList();
        if (ids.Count == 0) return false;
        CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Singularity);
        foreach (var id in ids) CustomWinnerHolder.WinnerIds.Add(id);
        Logger.Info("収束でゲームが終わったので、特異点が勝利を乗っ取った", nameof(Singularity));
        return true;
    }
}
