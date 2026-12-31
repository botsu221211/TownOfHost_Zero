using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// カリブー / Caribou (TOH_Zero・クルー陣営)
/// 「ソリを引く助手」
/// ・ペットを撫でると、近くでいちばん近い人をソリに乗せて、決まった秒数だけ一緒に移動する
///   乗せた人は自分では歩けず、カリブーの少し後ろについてくる(ソリに引かれる)
/// ・ソリの間、カリブーは足が速くなり、視界が広くなる
/// ・ソリの間、カリブーと乗っている人の名前に黄色い ☆ がつく(全員の画面)
/// ・設定で「轢き殺し」を on にすると、キルクールが明けてからソリで初めてぶつかった人をキルする(各ターン 1 回まで)
/// ・ペットのクールタイムはベントのクールタイムで見える(エンジニア)
/// </summary>
public sealed class Caribou : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Caribou),
            player => new Caribou(player),
            CustomRoles.Caribou,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 2800,
            SetupOptionItem,
            "カリブー",
            "#a0693c"
        );
    public Caribou(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        passengerId = byte.MaxValue;
        rideEndAt = -1f;
        killReadyAt = -1f;
        killedThisTurn = false;
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
    }

    private static OptionItem OptionCooldown;
    private static OptionItem OptionRideTime;
    private static OptionItem OptionVision;
    private static OptionItem OptionSpeed;
    private static OptionItem OptionCanKill;
    private static OptionItem OptionKillCooldown;
    enum OptionName
    {
        CaribouCooldown,
        CaribouRideTime,
        CaribouVision,
        CaribouSpeed,
        CaribouCanKill,
        CaribouKillCooldown,
    }

    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.CaribouCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRideTime = FloatOptionItem.Create(RoleInfo, 11, OptionName.CaribouRideTime, new(0f, 180f, 0.5f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionVision = IntegerOptionItem.Create(RoleInfo, 12, OptionName.CaribouVision, new(1, 3, 1), 2, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionSpeed = IntegerOptionItem.Create(RoleInfo, 13, OptionName.CaribouSpeed, new(1, 3, 1), 1, false);
        OptionCanKill = BooleanOptionItem.Create(RoleInfo, 14, OptionName.CaribouCanKill, false, false);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 15, OptionName.CaribouKillCooldown, new(1f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds)
            .SetParent(OptionCanKill);
    }

    /// <summary>乗せられる距離(これより遠い人は乗せない)</summary>
    private const float PickUpRange = 2f;
    /// <summary>ぶつかったとみなす距離(轢き殺し)</summary>
    private const float HitRange = 0.6f;
    /// <summary>乗っている人は、カリブーがこの秒数前にいた所についてくる(壁の中に入らないように、通った道をなぞる)</summary>
    private const float TrailDelay = 0.3f;
    /// <summary>乗っている人を動かす間隔(秒)</summary>
    private const float SnapInterval = 0.1f;
    private static readonly string Star = Utils.ColorString(Color.yellow, "☆");
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【カリブー】");

    /// <summary>ソリに乗っている人(いなければ byte.MaxValue)</summary>
    private byte passengerId;
    /// <summary>ソリが終わる時刻(ソリ中でなければ -1)</summary>
    private float rideEndAt;
    private float lastSnapAt;
    private int lastShownLeft = -1;
    /// <summary>カリブーが通った道(時刻, 位置)</summary>
    private readonly List<(float t, Vector2 pos)> trail = new();
    /// <summary>ソリの間に自分の速さへ足した量 / 乗っている人の速さへ足した量(速さは増減で変える決まり)</summary>
    private float myDelta;
    private float passengerDelta;
    /// <summary>轢き殺しができるようになる時刻(-1 はこのターンまだ数え始めていない)</summary>
    private float killReadyAt;
    private bool killedThisTurn;

    private static float Now => Time.realtimeSinceStartup;
    private bool Riding => rideEndAt >= 0f;
    private bool CanRunOverNow => OptionCanKill.GetBool() && !killedThisTurn && killReadyAt >= 0f && Now >= killReadyAt;

    /// <summary>ソリに乗っているか(カリブー本人・乗っている人)</summary>
    public static bool IsOnSled(PlayerControl pc)
    {
        if (pc == null) return false;
        foreach (var p in Main.AllPlayerControls)
        {
            if (p.GetRoleClass() is not Caribou c || !c.Riding) continue;
            if (c.Player == pc || c.passengerId == pc.PlayerId) return true;
        }
        return false;
    }

    // ソリ中は、カリブー本人と乗っている人に黄色い ☆(全員の画面)
    private static string GetMarkOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        seen ??= seer;
        return !isForMeeting && IsOnSled(seen) ? Star : "";
    }

    // ───── ペット: ソリに乗せる ─────
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => Riding ? PetAbility.Unusable : OptionCooldown.GetFloat();
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || Riding || !GameStates.IsInTask) return;
        if (Player.inVent || Player.onLadder || Player.inMovingPlat) { PetAbility.KeepCooldown = true; return; }

        var me = Player.GetTruePosition();
        var target = Main.AllAlivePlayerControls
            .Where(p => p.PlayerId != Player.PlayerId && !CustomNetObject.Is(p) && !p.inVent && !p.onLadder && !p.inMovingPlat && !IsOnSled(p))
            .Select(p => (p, d: Vector2.Distance(me, p.GetTruePosition())))
            .Where(x => x.d <= PickUpRange)
            .OrderBy(x => x.d)
            .Select(x => x.p)
            .FirstOrDefault();
        if (target == null)
        {
            Utils.SendMessageAutoSplit("近くにソリに乗せられる人がいない。", true, Title, Player.PlayerId);
            PetAbility.KeepCooldown = true;
            return;
        }
        StartRide(target);
    }

    private void StartRide(PlayerControl target)
    {
        passengerId = target.PlayerId;
        rideEndAt = Now + OptionRideTime.GetFloat();
        lastSnapAt = 0f;
        lastShownLeft = -1;
        trail.Clear();

        // カリブーは速く、乗っている人は自分では歩けない
        myDelta = AddSpeed(Player, OptionSpeed.GetInt());
        passengerDelta = SetSpeed(target, Main.MinSpeed);
        target.RpcSnapTo(Player.transform.position);
        Player.MarkDirtySettings();
        target.MarkDirtySettings();

        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} をソリに乗せた({OptionRideTime.GetFloat()}秒)", nameof(Caribou));
        Utils.SendMessageAutoSplit($"{Player.GetRealName(true)} のソリに乗せられた！しばらく一緒に移動します。", true, Title, target.PlayerId);
        Utils.NotifyRoles();
    }

    private void EndRide(string why, bool notify = true)
    {
        if (!Riding) return;
        var passenger = Utils.GetPlayerById(passengerId);
        rideEndAt = -1f;
        passengerId = byte.MaxValue;
        trail.Clear();

        if (Main.AllPlayerSpeed.ContainsKey(Player.PlayerId)) Main.AllPlayerSpeed[Player.PlayerId] -= myDelta;
        myDelta = 0f;
        if (passenger != null && Main.AllPlayerSpeed.ContainsKey(passenger.PlayerId))
            Main.AllPlayerSpeed[passenger.PlayerId] -= passengerDelta;
        passengerDelta = 0f;
        Player.MarkDirtySettings();
        passenger?.MarkDirtySettings();

        Logger.Info($"{Player.GetNameWithRole()} : ソリ終わり({why})", nameof(Caribou));
        if (!notify) return;
        // クールタイムはソリが終わってから数える
        PetAbility.ResetCooldown(Player);
        Utils.NotifyRoles();
    }

    /// <summary>pc の速さに amount を足して、足した量を返す</summary>
    private static float AddSpeed(PlayerControl pc, float amount)
    {
        if (!Main.AllPlayerSpeed.TryGetValue(pc.PlayerId, out var current)) return 0f;
        var target = Mathf.Max(current + amount, Main.MinSpeed);
        Main.AllPlayerSpeed[pc.PlayerId] = target;
        return target - current;
    }
    /// <summary>pc の速さを value にして、足した量を返す</summary>
    private static float SetSpeed(PlayerControl pc, float value)
    {
        if (!Main.AllPlayerSpeed.TryGetValue(pc.PlayerId, out var current)) return 0f;
        Main.AllPlayerSpeed[pc.PlayerId] = value;
        return value - current;
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        if (!Riding) return;
        var mul = OptionVision.GetInt();
        opt.SetFloat(FloatOptionNames.CrewLightMod, opt.GetFloat(FloatOptionNames.CrewLightMod) * mul);
        opt.SetFloat(FloatOptionNames.ImpostorLightMod, opt.GetFloat(FloatOptionNames.ImpostorLightMod) * mul);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        var now = Now;
        // 轢き殺しのクールはタスクターンが始まってから数える
        if (killReadyAt < 0f && OptionCanKill.GetBool() && Player.IsAlive()) killReadyAt = now + OptionKillCooldown.GetFloat();
        if (!Riding) return;

        var passenger = Utils.GetPlayerById(passengerId);
        if (!Player.IsAlive()) { EndRide("カリブーが死亡"); return; }
        if (passenger == null || passenger.Data == null || passenger.Data.Disconnected || !passenger.IsAlive()) { EndRide("乗っている人がいない"); return; }
        if (passenger.inVent) { EndRide("乗っている人がベントに入った"); return; }
        if (now >= rideEndAt) { EndRide("時間切れ"); return; }

        // 残り秒数の表示(本人の画面)
        var left = Mathf.CeilToInt(rideEndAt - now);
        if (left != lastShownLeft) { lastShownLeft = left; Utils.NotifyRoles(SpecifySeer: Player); }

        // 通った道を覚えて、乗っている人を少し後ろの位置へ動かす
        var pos = (Vector2)Player.transform.position;
        if (trail.Count == 0 || (trail[^1].pos - pos).sqrMagnitude > 0.0004f) trail.Add((now, pos));
        if (now - lastSnapAt >= SnapInterval && !Player.onLadder && !Player.inMovingPlat && !Player.inVent
            && !passenger.onLadder && !passenger.inMovingPlat)
        {
            lastSnapAt = now;
            var follow = pos;
            for (int i = trail.Count - 1; i >= 0; i--)
            {
                if (now - trail[i].t >= TrailDelay) { follow = trail[i].pos; trail.RemoveRange(0, i); break; }
                follow = trail[i].pos;
            }
            if (((Vector2)passenger.transform.position - follow).sqrMagnitude > 0.0025f) passenger.RpcSnapTo(follow);
        }

        if (CanRunOverNow) TryRunOver(passenger);
    }

    // ───── 轢き殺し ─────
    private void TryRunOver(PlayerControl passenger)
    {
        var me = Player.GetTruePosition();
        var victim = Main.AllAlivePlayerControls.FirstOrDefault(p =>
            p.PlayerId != Player.PlayerId && p.PlayerId != passenger.PlayerId && !CustomNetObject.Is(p) // ダミーは轢かない
            && !p.inVent && !p.onLadder && !p.inMovingPlat
            && Vector2.Distance(me, p.GetTruePosition()) <= HitRange);
        if (victim == null) return;

        // 最初にぶつかった人で、このターンの轢き殺しは終わり(守られていても)
        killedThisTurn = true;
        var info = new MurderInfo(Player, victim, Player, victim);
        if (!CheckMurderPatch.CheckForInvalidMurdering(info, true)) return;
        if (!CustomRoleManager.RunGuards(info, victim.GetRoleClass()) || !info.CanKill || !info.DoKill)
        {
            Logger.Info($"{Player.GetNameWithRole()} : {victim.GetNameWithRole()} を轢いたが守られた", nameof(Caribou));
            Utils.NotifyRoles(SpecifySeer: Player);
            return;
        }
        CustomRoleManager.CheckMurderInfos[Player.PlayerId] = info;
        victim.SetRealKiller(Player);
        Player.RpcMurderPlayer(victim);
        Logger.Info($"{Player.GetNameWithRole()} : {victim.GetNameWithRole()} をソリで轢いた", nameof(Caribou));
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ベントに入ったらソリは終わり
    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        EndRide("ベントに入った");
        return true;
    }

    // 会議になったらソリは終わり。会議の後は轢き殺しのクールを数え直す
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => EndRide("会議");
    public override void OnStartMeeting() => EndRide("会議");
    public override void AfterMeetingTasks()
    {
        killReadyAt = -1f;
        killedThisTurn = false;
    }
    public override void OnDestroy() => EndRide("役職が外れた", false);

    public override string GetProgressText(bool comms = false)
    {
        if (!OptionCanKill.GetBool() || !Player.IsAlive()) return "";
        if (killedThisTurn) return Utils.ColorString(Color.gray, "(轢)");
        return CanRunOverNow ? Utils.ColorString(Color.red, "(轢)") : Utils.ColorString(Color.gray, "(轢)");
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || seer != Player || seen != Player || !Riding) return "";
        return Utils.ColorString(Color.yellow, $"☆ソリ 残り{Mathf.CeilToInt(rideEndAt - Now)}秒");
    }
}
