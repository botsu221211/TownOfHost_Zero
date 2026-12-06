using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using TownOfHostY.Roles.Core;

namespace TownOfHostY.Modules;

/// <summary>
/// 人狼モード (TOH_Zero)。タスクターンが無く、会議だけで進むモード
/// ・試合が始まるとすぐ強制会議。会議が終わると、夜に選ばれていた人が死に、すぐにまた強制会議になる
/// ・インポスター(とジャッカル・一回だけキルできる役職)は、会議中に「自投票 → 投票」でキルする人を選ぶ(会議の後に死ぬ)
///   役職の能力も自投票で使う役職(イビルゲッサーなど)は、キルする人を選んだ後の自投票で能力が使える
/// ・シェリフ・ナイスゲッサー・ニムロッドは「自投票 → 投票」でその場で撃つ(クルーを撃つと自分が死ぬ)
/// ・純愛者・トトカルチョ・ジャッカルのサイドキック・クライアント・背徳者も「自投票 → 投票」で選ぶ
/// ・キルボタン・通報・緊急ボタン・タスク勝利は使えない
/// ・使える役職だけが設定に出て、配役される(Allowed)
/// オン/オフとキルの決まりはプリセット画面で選ぶ(プリセットごとに保存)
/// </summary>
public static class WerewolfMode
{
    public static readonly string Title = "<color=#c0392b>【人狼モード】</color>";

    /******** 設定(プリセット画面で選ぶ。設定画面には出さない) ********/
    private static OptionItem OptActive;
    private static OptionItem OptKillRule;
    public static readonly string[] KillRules = { "WerewolfKillTeam", "WerewolfKillEach" };

    public static void SetupCustomOption(int id)
    {
        OptActive = BooleanOptionItem.Create(id, "WerewolfMode", false, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.All)
            .SetHidden(true);
        OptKillRule = StringOptionItem.Create(id + 1, "WerewolfKillRule", KillRules, 0, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.All)
            .SetHidden(true);
    }

    /// <summary>人狼モードがオンか(プリセットの設定)</summary>
    public static bool Active => OptActive?.GetBool() == true;
    /// <summary>インポスターのキルは陣営で 1 晩に 1 人だけか(false なら 1 人ずつ)</summary>
    public static bool TeamKill => (OptKillRule?.GetValue() ?? 0) == 0;

    public static void SetActive(bool on)
    {
        OptActive?.SetValue(on ? 1 : 0);
    }
    public static void SetTeamKill(bool team)
    {
        OptKillRule?.SetValue(team ? 0 : 1);
    }

    /// <summary>試合中に人狼モードとして動くか</summary>
    public static bool InGame => Active && Options.CurrentGameMode == CustomGameMode.Standard && GameStates.IsInGame;

    /******** 使える役職 ********/
    public static readonly HashSet<CustomRoles> Allowed = new()
    {
        // インポスター
        CustomRoles.TimeThief, CustomRoles.Insider, CustomRoles.NekoKabocha, CustomRoles.EvilWatcher,
        CustomRoles.EvilGuesser,
        // マッドメイト
        CustomRoles.Madmate, CustomRoles.MadDictator, CustomRoles.MadGuesser, CustomRoles.MadFriedPotato,
        // クルー
        CustomRoles.Mayor, CustomRoles.Doctor, CustomRoles.Dictator, CustomRoles.NiceWatcher, CustomRoles.Bakery,
        CustomRoles.Nekomata, CustomRoles.FortuneTeller, CustomRoles.Psychic, CustomRoles.Nimrod,
        CustomRoles.NiceGuesser, CustomRoles.Sheriff, CustomRoles.FriedPotato,
        // 第三陣営
        CustomRoles.Jester, CustomRoles.Opportunist, CustomRoles.SchrodingerCat, CustomRoles.Executioner,
        CustomRoles.Jackal, CustomRoles.JClient, CustomRoles.FoxSpirit, CustomRoles.Immoralist,
        CustomRoles.LoveCutter, CustomRoles.PlatonicLover, CustomRoles.Totocalcio,
        CustomRoles.Infectioner, CustomRoles.Neet, CustomRoles.FirstVictim, CustomRoles.Stefinder,
    };

    /// <summary>人狼モードで隠す役職か(属性は隠さない)</summary>
    public static bool IsExcluded(CustomRoles role) => !role.IsAddOn() && !Allowed.Contains(role);
    /// <summary>今は使えない役職か(人狼モードがオンで、使える役職でない)</summary>
    public static bool IsDisabled(CustomRoles role) => Active && IsExcluded(role);

    /// <summary>キルを一回だけ自投票で使える役職</summary>
    private static readonly HashSet<CustomRoles> OneShotKillers = new()
    {
        CustomRoles.MadFriedPotato, CustomRoles.Infectioner, CustomRoles.Neet, CustomRoles.FirstVictim, CustomRoles.Stefinder,
    };
    /// <summary>その場で撃つ役職(クルーを撃つと自分が死ぬ)</summary>
    private static readonly HashSet<CustomRoles> Shooters = new()
    {
        CustomRoles.Sheriff, CustomRoles.NiceGuesser, CustomRoles.Nimrod,
    };

    /******** 試合ごとの状態 ********/
    private enum Kind { Kill, Sidekick, Shoot, Lover, Bet, Search }

    private static readonly Dictionary<byte, Kind> selecting = new();
    private static readonly HashSet<(byte, Kind)> doneThisMeeting = new();
    /// <summary>夜に死ぬ人(キルした人 → 死ぬ人)</summary>
    private static readonly Dictionary<byte, byte> nightKills = new();
    private static readonly HashSet<byte> usedOneShot = new();
    /// <summary>霊媒師に知らせ済みの追放者</summary>
    private static readonly HashSet<byte> toldExiled = new();
    /// <summary>キルを実行している間だけ true(キルボタンのキルは止めるが、これは通す)</summary>
    public static bool ExecutingKill { get; private set; }
    private static int generation;

    [Attributes.GameModuleInitializer]
    public static void Init()
    {
        selecting.Clear();
        doneThisMeeting.Clear();
        nightKills.Clear();
        usedOneShot.Clear();
        toldExiled.Clear();
        ExecutingKill = false;
        generation++;
    }

    private static void Tell(byte to, string text) => Utils.SendMessageAutoSplit(text, true, Title, to);
    private static string Name(PlayerControl pc) => pc?.GetRealName(true) ?? "";

    private static bool IsImpostorKiller(PlayerControl pc)
        => pc != null && pc.GetCustomRole().GetCustomRoleTypes() == CustomRoleTypes.Impostor && pc.Is(CountTypes.Impostor);

    /// <summary>この人が今の会議で自投票から選べる物(上から順に使う)</summary>
    private static IEnumerable<Kind> KindsFor(PlayerControl pc)
    {
        var role = pc.GetCustomRole();
        var roleClass = pc.GetRoleClass();
        if (IsImpostorKiller(pc) || role == CustomRoles.Jackal
            || (OneShotKillers.Contains(role) && !usedOneShot.Contains(pc.PlayerId)))
            yield return Kind.Kill;
        if (roleClass is Roles.Neutral.Jackal jackal && jackal.CanSidekickInMeeting) yield return Kind.Sidekick;
        if (Shooters.Contains(role)) yield return Kind.Shoot;
        if (roleClass is Roles.Neutral.PlatonicLover lover && lover.CanMakeLoverInMeeting) yield return Kind.Lover;
        if (roleClass is Roles.Neutral.Totocalcio toto && toto.CanBetInMeeting) yield return Kind.Bet;
        if (role is CustomRoles.JClient or CustomRoles.Immoralist) yield return Kind.Search;
    }

    private static string Describe(Kind kind) => kind switch
    {
        Kind.Kill => "キルする人",
        Kind.Sidekick => "サイドキックにする人",
        Kind.Shoot => "撃つ人(クルーを撃つと自分が死ぬ)",
        Kind.Lover => "恋人にする人",
        Kind.Bet => "賭ける人",
        Kind.Search => "主人かどうか調べる人",
        _ => "",
    };

    /******** 会議 ********/

    /// <summary>会議の始め(ホスト)。自投票で使える物を本人に知らせる</summary>
    public static void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || !InGame) return;
        selecting.Clear();
        doneThisMeeting.Clear();
        int gen = generation;
        _ = new LateTask(() =>
        {
            if (gen != generation || !GameStates.IsMeeting) return;
            foreach (var pc in Main.AllAlivePlayerControls)
            {
                var kinds = KindsFor(pc).ToList();
                if (kinds.Count == 0) continue;
                var text = "自投票してから誰かに投票すると、" + string.Join("。\nもう一度自投票すると、", kinds.Select(Describe)) + "を選べます。";
                if (kinds.Contains(Kind.Kill))
                    text += IsImpostorKiller(pc) && TeamKill
                        ? "\n(キルはインポスター陣営で 1 晩に 1 人。最後に選んだ人になります。選んだ人は会議の後に死にます)"
                        : "\n(選んだ人は会議の後に死にます)";
                if (OneShotKillers.Contains(pc.GetCustomRole())) text += "\n(キルは一回だけ)";
                text += "\n選んでいる途中でスキップするとやめられます。";
                Tell(pc.PlayerId, text);
            }
            TellPsychics();
        }, 4f, "WerewolfMode.Guide");
    }

    /// <summary>霊媒師: 前の会議で追放された人の役職を知らせる(人狼モードはベントで選べないので)</summary>
    private static void TellPsychics()
    {
        var exiled = PlayerState.AllPlayerStates
            .Where(kv => kv.Value.IsDead && kv.Value.DeathReason == CustomDeathReason.Vote && !toldExiled.Contains(kv.Key))
            .Select(kv => kv.Key).ToList();
        if (exiled.Count == 0) return;
        foreach (var id in exiled) toldExiled.Add(id);
        // 霊媒師の設定(霊視できる回数・陣営だけ表示・キル役職だけ・番犬はインポスター)は霊媒師の表示に任せる
        foreach (var pc in Main.AllAlivePlayerControls.Where(p => p.Is(CustomRoles.Psychic)))
        {
            if (pc.GetRoleClass() is not Roles.Crewmate.Psychic psychic) continue;
            var names = exiled.Where(psychic.RevealInMeeting)
                .Select(id => Main.AllPlayerNames.TryGetValue(id, out var n) ? n : "").ToList();
            if (names.Count == 0) continue;
            Utils.SendMessageAutoSplit($"{string.Join("・", names)} を霊視しました。結果は名前の所に出ます。", true,
                Utils.ColorString(Utils.GetRoleColor(CustomRoles.Psychic), "【霊媒師】"), pc.PlayerId);
        }
        Utils.NotifyRoles(isForMeeting: true, NoCache: true);
    }

    /// <summary>
    /// 投票を受け取った時(ホスト・役職の判定より先)。
    /// null: 人狼モードでは何もしない(普通の投票・役職の自投票へ) / false: 投票をなかったことにする
    /// </summary>
    public static bool? CheckVote(PlayerControl voter, PlayerControl votedFor)
    {
        if (!AmongUsClient.Instance.AmHost || !InGame || voter == null || !voter.IsAlive()) return null;
        if (selecting.Remove(voter.PlayerId, out var kind))
        {
            if (votedFor == null)
            {
                Tell(voter.PlayerId, "選ぶのをやめました。");
                return false;
            }
            if (votedFor.PlayerId == voter.PlayerId) return null; // もう一度自投票したら普通の自投票(役職の能力)
            if (Apply(voter, votedFor, kind)) doneThisMeeting.Add((voter.PlayerId, kind));
            Utils.NotifyRoles(isForMeeting: true, NoCache: true);
            return false;
        }
        if (votedFor == null || votedFor.PlayerId != voter.PlayerId) return null;
        var next = KindsFor(voter).Where(k => !doneThisMeeting.Contains((voter.PlayerId, k))).Cast<Kind?>().FirstOrDefault();
        if (next == null) return null; // もう選び終わっている: 役職の自投票へ
        selecting[voter.PlayerId] = next.Value;
        Tell(voter.PlayerId, $"{Describe(next.Value)}に投票してください。\n(スキップでやめる・もう一度自投票すると普通の自投票になる)");
        return false;
    }

    /// <summary>選んだ物を実行する。選べたら true</summary>
    private static bool Apply(PlayerControl voter, PlayerControl target, Kind kind)
    {
        if (!target.IsAlive())
        {
            Tell(voter.PlayerId, "生きている人を選んでください。");
            return false;
        }
        switch (kind)
        {
            case Kind.Kill:
                if (IsImpostorKiller(voter) && IsImpostorKiller(target) || voter.Is(CustomRoles.Jackal) && target.Is(CountTypes.Jackal))
                {
                    Tell(voter.PlayerId, "仲間は選べません。");
                    return false;
                }
                if (IsImpostorKiller(voter) && TeamKill)
                {
                    foreach (var k in nightKills.Keys.Where(id => IsImpostorKiller(Utils.GetPlayerById(id))).ToList()) nightKills.Remove(k);
                    nightKills[voter.PlayerId] = target.PlayerId;
                    foreach (var imp in Main.AllAlivePlayerControls.Where(IsImpostorKiller))
                        Tell(imp.PlayerId, imp.PlayerId == voter.PlayerId
                            ? $"今夜キルする人を {Name(target)} にしました。会議の後に死にます。"
                            : $"{Name(voter)} が、今夜キルする人を {Name(target)} にしました。");
                }
                else
                {
                    nightKills[voter.PlayerId] = target.PlayerId;
                    Tell(voter.PlayerId, $"今夜キルする人を {Name(target)} にしました。会議の後に死にます。");
                }
                Logger.Info($"夜のキル: {voter.GetNameWithRole()} => {target.GetNameWithRole()}", nameof(WerewolfMode));
                return true;

            case Kind.Sidekick:
                if (voter.GetRoleClass() is not Roles.Neutral.Jackal jackal || !jackal.CanSidekickInMeeting) return false;
                if (target.Is(CountTypes.Jackal))
                {
                    Tell(voter.PlayerId, "仲間は選べません。");
                    return false;
                }
                jackal.SetSidekick(voter, target);
                Tell(voter.PlayerId, $"{Name(target)} をサイドキックにしました。");
                return true;

            case Kind.Shoot:
                Shoot(voter, target);
                return true;

            case Kind.Lover:
                if (voter.GetRoleClass() is not Roles.Neutral.PlatonicLover lover || !lover.MakeLoverInMeeting(target)) return false;
                Tell(voter.PlayerId, $"{Name(target)} と恋人になりました。");
                return true;

            case Kind.Bet:
                if (voter.GetRoleClass() is not Roles.Neutral.Totocalcio toto || !toto.BetInMeeting(target)) return false;
                Tell(voter.PlayerId, $"{Name(target)} に賭けました。");
                return true;


            case Kind.Search:
                bool hit = voter.Is(CustomRoles.JClient) ? target.Is(CountTypes.Jackal) && !target.Is(CustomRoles.JClient)
                    : target.Is(CustomRoles.FoxSpirit);
                var master = voter.Is(CustomRoles.JClient) ? "ジャッカル" : "妖狐";
                Tell(voter.PlayerId, hit ? $"{Name(target)} は{master}です！" : $"{Name(target)} は{master}ではありません。");
                return true;
        }
        return false;
    }

    /// <summary>その場で撃つ(シェリフ・ナイスゲッサー・ニムロッド)。クルーを撃つと自分が死ぬ</summary>
    private static void Shoot(PlayerControl shooter, PlayerControl target)
    {
        // シェリフはシェリフの設定(マッドメイト・第三陣営をキルできるか)どおり。ほかはクルーを撃つと誤射
        bool misfire = shooter.Is(CustomRoles.Sheriff)
            ? !Roles.Crewmate.Sheriff.CanBeKilledBy(target)
            : target.GetCustomRole().IsCrewmate();
        var victim = misfire ? shooter : target;
        Logger.Info($"人狼モードで撃った: {shooter.GetNameWithRole()} => {target.GetNameWithRole()}{(misfire ? " (誤射で自分が死ぬ)" : "")}", nameof(WerewolfMode));
        MeetingKill(shooter, victim, misfire ? CustomDeathReason.Misfire : CustomDeathReason.Kill);
        Utils.SendMessageAutoSplit(misfire
            ? $"{Name(shooter)} は撃ち間違えて死亡しました。"
            : $"{Name(target)} が撃たれて死亡しました。", true, Title);
    }

    /// <summary>会議中に死なせる(ゲッサーと同じ死に方)</summary>
    public static void MeetingKill(PlayerControl killer, PlayerControl victim, CustomDeathReason reason)
    {
        var state = PlayerState.GetByPlayerId(victim.PlayerId);
        if (state == null) return;
        state.DeathReason = reason;
        CustomRoleManager.CheckMurderInfos[victim.PlayerId] = new MurderInfo(killer, victim, victim, victim);
        victim.RpcMurderPlayer(victim, true);
        victim.SetRealKiller(killer);
        foreach (var pc in Main.AllPlayerControls) pc.KillFlash();
        if (MeetingHud.Instance == null) return;
        foreach (var va in MeetingHud.Instance.playerStates)
        {
            if (va.VotedForId != victim.PlayerId && va.PlayerId != victim.PlayerId) continue;
            MeetingHud.Instance.RpcClearVote(va.PlayerId);
        }
    }

    /******** 会議の後 ********/

    /// <summary>追放の画面が終わった時(ホスト)。夜のキル → すぐ強制会議</summary>
    public static void AfterMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || !InGame) return;
        selecting.Clear();
        int gen = generation;
        // 追放・会議中に決まった死亡(0.6 秒)の後に、夜のキルを行う
        _ = new LateTask(() =>
        {
            if (gen != generation || !InGame) return;
            ExecuteNightKills();
        }, 1.2f, "WerewolfMode.NightKill");
        _ = new LateTask(() =>
        {
            if (gen != generation) return;
            StartMeeting();
        }, 2.6f, "WerewolfMode.ForceMeeting");
    }

    private static void ExecuteNightKills()
    {
        var kills = nightKills.ToList();
        nightKills.Clear();
        foreach (var (killerId, targetId) in kills)
        {
            var killer = Utils.GetPlayerById(killerId);
            var target = Utils.GetPlayerById(targetId);
            if (killer == null || target == null || !killer.IsAlive() || !target.IsAlive()) continue;
            if (OneShotKillers.Contains(killer.GetCustomRole())) usedOneShot.Add(killerId);
            Logger.Info($"夜のキルを実行: {killer.GetNameWithRole()} => {target.GetNameWithRole()}", nameof(WerewolfMode));
            ExecutingKill = true;
            try
            {
                // キル能力の無い役職(ニートなど)のキルは、普通の処理では守り(メディック・ガーディングなど)を通らないので、ここで先に通す
                if (killer.GetRoleClass() is not Roles.Core.Interfaces.IKiller)
                {
                    var guardInfo = new MurderInfo(killer, target, target, target);
                    if (!CustomRoleManager.RunGuards(guardInfo, target.GetRoleClass()) || !guardInfo.CanKill)
                    {
                        Logger.Info($"夜のキルは守られた: {killer.GetNameWithRole()} => {target.GetNameWithRole()}", nameof(WerewolfMode));
                        continue;
                    }
                }
                // 離れていてもキルできるように、見た目は本人が倒れる形にする(役職のキルの処理・守りなどは普通に通る)
                CustomRoleManager.OnCheckMurder(killer, target, target, target, killerMyselfInvoke: true);
            }
            catch (Exception ex) { Logger.Exception(ex, nameof(WerewolfMode)); }
            finally { ExecutingKill = false; }
        }
    }

    /// <summary>強制会議を開く(試合が終わっていなければ)</summary>
    private static void StartMeeting()
    {
        if (!InGame || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;
        if (MeetingHud.Instance || ExileController.Instance || GameStates.IsMeeting) return;
        var reporter = PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.IsAlive()
            ? PlayerControl.LocalPlayer
            : Main.AllAlivePlayerControls.FirstOrDefault();
        if (reporter == null) return;
        Logger.Info("人狼モード: 強制会議", nameof(WerewolfMode));
        ReportDeadBodyPatch.ForceMeeting(reporter);
    }

    /// <summary>イントロが終わった時(ホスト)。すぐに最初の会議を開く</summary>
    public static void OnIntroDestroyed()
    {
        if (!AmongUsClient.Instance.AmHost || !InGame) return;
        int gen = generation;
        Utils.SendMessageAutoSplit("人狼モードです。タスクターンはありません。会議だけで進みます。", true, Title);
        _ = new LateTask(() =>
        {
            if (gen != generation) return;
            StartMeeting();
        }, 3f, "WerewolfMode.FirstMeeting");
    }

    /// <summary>通報・緊急ボタンを止めるか(強制会議は通す)</summary>
    public static bool BlockReport(bool forced) => InGame && !forced;
    /// <summary>キルボタンのキルを止めるか(夜のキルは通す)</summary>
    public static bool BlockKill() => InGame && !ExecutingKill;
}
