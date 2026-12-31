using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// /revive: 死んだ人を生き返らせる(ホストだけ・テストプレイのデバッグ用)。
/// TownOfHost_L の Modules/Revive.cs (GPL-3.0) を TOH_Zero 向けに縮めて移植したもの。
///
/// 死ぬと全員の画面でその人の役職が幽霊の役職に替わるので、見る人ごとに生きている時の役職を SetRole で送り直し、
/// PlayerInfo の IsDead を戻して全員に送る。ホストとほかの人の画面では、その場で生きている体に戻る。
/// 本編の決まりで直せないこと(TownOfHost_L の作者が実機で確認):
/// ・生き返った本人の画面は、インポスター系の役職ならその場で戻るが、クルー系の役職は次の会議まで
///   幽霊のボタンと「死亡した」の見出しが残り、通報ボタンも出ない
///   (壁もすり抜けて歩ける。TOH_Zero では本人の画面でだけ一度インポスターにしてから戻す: ReviveCrewClient。実機で確かめ中)
/// ・死体を消す RPC が無いので、ほかの人の画面には死体が残る(ホストの画面では消す)。生き返った人の死体は通報できないようにする
/// 会議・追放の演出の間と会議明けの直後は行わず、予約しておいて安全になった所で 1 人ずつ行う。
/// 生き返らせた直後(SetRole が落ち着く前)に会議を開くと客の会議の画面が壊れるので、その間の通報は止める。
/// </summary>
public static class Revive
{
    private static readonly string Title = Utils.ColorString(new Color32(120, 220, 140, 255), "【復活】");
    /// <summary>会議・追放が終わってから、生き返らせるまでに空ける秒数(会議明けの役職の配り直しを待つ)</summary>
    private const float AfterMeetingGap = 3f;
    /// <summary>続けて生き返らせる時に空ける秒数</summary>
    private const float BetweenRevives = 1f;
    /// <summary>SetRole を送ってから会議を開けるようになるまでの秒数</summary>
    private const float SettleTime = 2.5f;

    private static readonly List<byte> pending = new();
    private static float lastMeetingAt = float.NegativeInfinity;
    private static float nextReviveAt;
    private static float settlingUntil;
    // 試合ごとに増やす。遅れて走る処理が前の試合の人に触らないように比べる
    private static int generation;

    [GameModuleInitializer]
    public static void Init()
    {
        pending.Clear();
        lastMeetingAt = float.NegativeInfinity;
        nextReviveAt = 0f;
        settlingUntil = 0f;
        generation++;
    }

    /// <summary>/revive ID・色・名前(ホストだけ・試合中だけ)</summary>
    public static void Command(PlayerControl host, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || host == null || !host.AmOwner) return;
        if (!GameStates.IsInGame)
        {
            Reply(host, "/revive は試合中だけ使えます。");
            return;
        }
        if (args.Length < 2)
        {
            Reply(host, "使い方: /revive <ID・色・名前>");
            return;
        }
        var target = Moderator.FindTarget(string.Join(" ", args.Skip(1)));
        if (target == null || CustomNetObject.Is(target))
        {
            Reply(host, "その人が見つかりません。");
            return;
        }
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        if (target.Data == null || target.Data.Disconnected || state == null)
        {
            Reply(host, "その人はもう部屋にいません。");
            return;
        }
        if (!state.IsDead)
        {
            Reply(host, $"{Moderator.PlainName(target)} は生きています。");
            return;
        }
        if (pending.Contains(target.PlayerId))
        {
            Reply(host, $"{Moderator.PlainName(target)} はもう復活の予約をしています。");
            return;
        }
        pending.Add(target.PlayerId);
        Logger.Info($"復活を予約: {target.GetNameWithRole()}", nameof(Revive));
        Reply(host, CanRunNow(Time.realtimeSinceStartup)
            ? $"{Moderator.PlainName(target)} を生き返らせます。"
            : $"{Moderator.PlainName(target)} を、会議が終わって少ししたら生き返らせます。");
    }

    /// <summary>復活を予約する (テストモードから呼ぶ)。会議の間などは、安全になってから 1 人ずつ行う</summary>
    public static void Reserve(byte playerId)
    {
        if (!AmongUsClient.Instance.AmHost || pending.Contains(playerId)) return;
        pending.Add(playerId);
        Logger.Info($"復活を予約: {Utils.GetPlayerById(playerId)?.GetNameWithRole()}", nameof(Revive));
    }

    private static void Reply(PlayerControl to, string text) => Utils.SendMessageAutoSplit(text, true, Title, to.PlayerId);

    /// <summary>
    /// この通報を止めるか(ReportDeadBodyPatch から呼ぶ)。
    /// 生き返った人の残った死体の通報と、生き返らせた直後(SetRole が落ち着く前)の通報・ボタンを止める
    /// </summary>
    public static bool BlockReport(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        if (!AmongUsClient.Instance.AmHost) return false;
        if (target != null && target.PlayerId != reporter?.PlayerId
            && PlayerState.GetByPlayerId(target.PlayerId) is { IsDead: false })
        {
            Logger.Info($"生き返った人の死体なので通報しない: {reporter?.GetNameWithRole()} => {target.PlayerName}", nameof(Revive));
            return true;
        }
        if (Time.realtimeSinceStartup < settlingUntil)
        {
            Logger.Info($"生き返らせた直後なので通報しない: {reporter?.GetNameWithRole()}", nameof(Revive));
            return true;
        }
        return false;
    }

    private static bool CanRunNow(float now)
    {
        if (!GameStates.IsInTask || MeetingHud.Instance || ExileController.Instance || AntiBlackout.IsCached) return false;
        return now - lastMeetingAt >= AfterMeetingGap;
    }

    private static void Update()
    {
        var client = AmongUsClient.Instance;
        if (!client || !client.AmHost || !GameStates.IsInGame) return;
        float now = Time.realtimeSinceStartup;
        if (MeetingHud.Instance || ExileController.Instance) lastMeetingAt = now;
        if (pending.Count == 0 || now < nextReviveAt || !CanRunNow(now)) return;
        while (pending.Count > 0)
        {
            byte id = pending[0];
            pending.RemoveAt(0);
            var pc = Utils.GetPlayerById(id);
            if (pc == null || pc.Data == null || pc.Data.Disconnected) continue;
            var state = PlayerState.GetByPlayerId(id);
            if (state == null || !state.IsDead) continue;
            nextReviveAt = now + BetweenRevives;
            try { Execute(pc, state); }
            catch (System.Exception ex) { Logger.Exception(ex, nameof(Revive)); }
            return;
        }
    }

    private static void Execute(PlayerControl pc, PlayerState state)
    {
        Logger.Info($"復活: {pc.GetNameWithRole()}", nameof(Revive));
        state.IsDead = false;
        state.RealKiller = (System.DateTime.MinValue, byte.MaxValue);
        Main.AfterMeetingDeathPlayers.Remove(pc.PlayerId);
        settlingUntil = Time.realtimeSinceStartup + SettleTime;
        // 手元の IsDead はすぐ戻す(この後すぐに会議が始まっても、生きている人として扱われるように)
        pc.Data.IsDead = false;
        int gen = generation;

        // 見る人ごとに、生きている時の見え方を送り直す
        foreach (var viewer in Main.AllPlayerControls)
        {
            if (viewer == null || viewer.Data == null || viewer.Data.Disconnected || CustomNetObject.Is(viewer)) continue;
            var clientId = viewer.GetClientId();
            if (clientId == -1) continue;
            try
            {
                var living = LivingRole(pc, viewer);
                if (viewer.PlayerId == pc.PlayerId && !pc.AmOwner && !IsImpostorType(living))
                    ReviveCrewClient(pc, clientId, living, gen);
                else pc.RpcSetRoleDesync(living, clientId);
            }
            catch (System.Exception ex) { Logger.Exception(ex, nameof(Revive)); }
        }

        if (pc.GetRoleClass() is Roles.Crewmate.Crown crown) crown.OnRevived();
        if (pc.GetRoleClass() is Roles.Impostor.Thanatophobia thanatophobia) thanatophobia.OnRevived();

        // 残った死体はホストの画面で消す(死体を探す役職・矢印に拾われないように)。ほかの人の画面には残る
        try
        {
            foreach (var body in UnityEngine.Object.FindObjectsOfType<DeadBody>())
                if (body != null && body.ParentId == pc.PlayerId) UnityEngine.Object.Destroy(body.gameObject);
        }
        catch (System.Exception ex) { Logger.Exception(ex, nameof(Revive)); }

        // PlayerInfo は SetRole の後に届ける(宛先を決めた RPC と全員宛ての PlayerInfo は順番が保たれない)
        _ = new LateTask(() =>
        {
            if (gen != generation || pc == null || pc.Data == null || state.IsDead || !GameStates.IsInGame) return;
            pc.Data.IsDead = false;
            // 会議・追放の間は送らない(会議明けに全員分が送り直される)
            if (!MeetingHud.Instance && !ExileController.Instance && !AntiBlackout.IsCached) pc.Data.MarkDirty();
            try
            {
                // ホストの画面の体を生きている見た目に戻す(ほかの人の画面は SetRole で戻る)
                pc.Revive();
                pc.ResetKillCooldown();
                pc.SetKillCooldown();
                pc.RpcResetAbilityCooldown();
                pc.MarkDirtySettings();
            }
            catch (System.Exception ex) { Logger.Exception(ex, nameof(Revive)); }
            RestorePet(pc);
            // 本人の画面は SetRole の時まだ幽霊だったので、ファントムなどのボタンが出ないことがある。生きた状態が届いてから役職を送り直す
            // (クルー系の客は ReviveCrewClient が後で送り直す)
            _ = new LateTask(() =>
            {
                if (gen != generation || pc == null || pc.Data == null || pc.Data.Disconnected || !pc.IsAlive() || !GameStates.IsInTask) return;
                if (MeetingHud.Instance || ExileController.Instance) return;
                var living = LivingRole(pc, pc);
                if (!pc.AmOwner && !IsImpostorType(living)) return;
                pc.RpcSetRoleDesync(living, pc.GetClientId());
                pc.RpcResetAbilityCooldown();
                pc.SetKillCooldown();
                Logger.Info($"{pc.GetNameWithRole()}: 本人の画面のボタンを戻すため、役職 {living} を送り直した", nameof(Revive));
            }, 0.4f, "Revive_SelfRole");
            // 自分の画面でだけインポスターの人(ジャッカルなど)が生き返った時は、その人の画面で本物のインポスターをクルーに見せる
            StandardIntroHelper.HideImpostorsFromDesyncPlayers();
            Utils.NotifyRoles(ForceLoop: true);
            Utils.SendMessageAutoSplit($"{Moderator.PlainName(pc)} が生き返りました。", true, Title);
        }, 0.2f, "Revive_Data");
    }

    /// <summary>死んだ時に外したペット (PlayerControlDiePatch) を、元のペットに戻す</summary>
    private static void RestorePet(PlayerControl pc)
    {
        try
        {
            if (Camouflage.IsCamouflage || !string.IsNullOrEmpty(pc.Data.DefaultOutfit?.PetId)) return;
            if (!Camouflage.PlayerSkins.TryGetValue(pc.PlayerId, out var original) || string.IsNullOrEmpty(original.PetId)) return;
            pc.RpcSetPet(original.PetId);
            Logger.Info($"{pc.GetNameWithRole()}: ペットを戻した ({original.PetId})", nameof(Revive));
        }
        catch (System.Exception ex) { Logger.Exception(ex, nameof(Revive)); }
    }

    private static bool IsImpostorType(RoleTypes role)
        => role is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper;

    /// <summary>
    /// クルー系の役職で生き返った本人の画面: 本編の客はクルー系の SetRole では幽霊から戻らず、
    /// 次の会議まで壁をすり抜けて歩ける・幽霊のボタンが残る。インポスター系の SetRole なら戻るので、
    /// 本人の画面でだけ一度インポスターにしてから、1 秒後に本当の役職に戻す。
    /// その間に本物のインポスターが仲間に見えないよう、本人の画面では先にクルーに見せておく(会議明けの配り直しで元に戻る)
    /// </summary>
    private static void ReviveCrewClient(PlayerControl pc, int clientId, RoleTypes living, int gen)
    {
        foreach (var imp in Main.AllPlayerControls)
        {
            if (imp == null || imp.PlayerId == pc.PlayerId || CustomNetObject.Is(imp) || !Roles.Crewmate.GuardDog.IsRealImpostorSide(imp)) continue;
            imp.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
        }
        pc.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
        Logger.Info($"{pc.GetNameWithRole()}: 本人の画面で幽霊から戻すため、一度インポスターにする", nameof(Revive));
        _ = new LateTask(() =>
        {
            if (gen != generation || pc == null || pc.Data == null || pc.Data.Disconnected || !pc.IsAlive() || !GameStates.IsInGame) return;
            if (MeetingHud.Instance || ExileController.Instance) return; // 会議明けの配り直しに任せる
            pc.RpcSetRoleDesync(living, clientId);
            pc.RpcResetAbilityCooldown();
            Logger.Info($"{pc.GetNameWithRole()}: 本人の画面の役職を {living} に戻した", nameof(Revive));
        }, BetweenRevives, "Revive_CrewClient");
    }

    /// <summary>生きている pc を viewer の画面でどの役職に見せるか(試合の始めの配り方と同じ決まり)</summary>
    private static RoleTypes LivingRole(PlayerControl pc, PlayerControl viewer)
    {
        var role = pc.GetCustomRole();
        var info = role.GetRoleInfo();
        bool desync = info?.IsDesyncImpostor == true;
        var baseRole = info?.BaseRoleType?.Invoke() ?? role.GetRoleTypes();

        if (viewer.PlayerId == pc.PlayerId)
            // ホストが自分の画面でだけインポスターの役職の時、ホストの画面ではクルー(キルボタンは MOD が出す)
            return pc.AmOwner && desync ? RoleTypes.Crewmate : Roles.Impostor.Thanatophobia.OwnViewRole(pc, baseRole);
        if (desync)
            // ホストの画面では科学者(配った時と同じ)、ほかの人の画面ではクルー
            return viewer.AmOwner ? RoleTypes.Scientist : RoleTypes.Crewmate;
        // 本物のインポスター側は、自分の画面でだけインポスターの人(ジャッカルなど)にはクルーに見せる
        if (Roles.Crewmate.GuardDog.IsRealImpostorSide(pc) && Roles.Crewmate.GuardDog.SeesImpostorsAsCrew(viewer))
            return RoleTypes.Crewmate;
        return baseRole;
    }

    [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
    private static class DrivePatch
    {
        public static void Postfix() => Update();
    }
}
