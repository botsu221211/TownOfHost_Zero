using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Roles.Core;

namespace TownOfHostY.Modules;

/// <summary>
/// 大乱闘モード (TOH_Zero)。全員が「乱闘者」(全員をキルできる) になって戦う。会議は開けない・サボタージュはできない
/// ・設定で、ノックアウター・波動砲・執行官・タンク・ブーメラン使い・ロケットランチャーも混ぜられる (乱闘者と合わせて、全員にランダムに配る)。
///   どの役職の攻撃でも、倒された時は同じ (ストックが 1 減って生き返る)。波動砲・タンク・ブーメラン使い・ロケットランチャーはインポスターなので、1 試合に 1 人まで
/// ・キルされても本当には死なず、ランダムな湧き地点へ飛ばされて生き返る (死体は残らない)。生き返った直後は少しの間キルされない
/// ・ストック制: ストック (残機) はキルされるたびに 1 減り、0 になると本当に死ぬ。最後の 1 人が勝ち
///   決めた秒数が過ぎると、生きている全員に、ほかの生きている人への矢印が出る
/// ・タイム制: 決めた時間が来たら終わり。一番キルした人が勝ち (同じ数なら全員)
/// 名前の横: ストック制は残りストック (全員に見える)、タイム制は自分の名前に残り秒数・全員の名前にキル数
/// </summary>
public static class BrawlMode
{
    public static readonly string Title = "<color=#ff3b6b>【大乱闘】</color>";

    /******** 設定 ********/
    private static OptionItem OptActive, OptRule, OptTimeLimit, OptStock, OptArrowTime, OptKillCooldown, OptInvincible;
    /// <summary>乱闘者と一緒に配る役職 (設定)</summary>
    private static readonly (CustomRoles role, string name)[] MixRoles =
    {
        (CustomRoles.Knockouter, "BrawlMixKnockouter"),
        (CustomRoles.WaveCannon, "BrawlMixWaveCannon"),
        (CustomRoles.Enforcer, "BrawlMixEnforcer"),
        (CustomRoles.Tank, "BrawlMixTank"),
        (CustomRoles.Boomerang, "BrawlMixBoomerang"),
        (CustomRoles.RocketLauncher, "BrawlMixRocketLauncher"),
    };
    private static readonly OptionItem[] OptMix = new OptionItem[MixRoles.Length];
    private static readonly string[] Rules = { "BrawlRuleStock", "BrawlRuleTime" };

    /// <summary>大乱闘モードの細かい設定 (大乱闘モードがオンの時だけ MOD の設定に出す)</summary>
    private static readonly HashSet<OptionItem> detailOptions = new();

    /// <summary>オン・オフはプリセット画面で切り替える (人狼モードと同じ)。細かい設定は MOD の設定に、オンの時だけ出す</summary>
    public static void SetupCustomOption(int id)
    {
        OptActive = BooleanOptionItem.Create(id, "BrawlMode", false, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.Standard)
            .SetHidden(true);
        OptionItem Detail(OptionItem o)
        {
            detailOptions.Add(o);
            return o.SetGameMode(CustomGameMode.Standard);
        }
        Detail(TextOptionItem.Create(id + 20, "BrawlMode", TabGroup.ModMainSettings).SetColor(new Color32(255, 59, 107, 255)));
        OptRule = Detail(StringOptionItem.Create(id + 1, "BrawlRule", Rules, 0, TabGroup.ModMainSettings, false));
        OptStock = Detail(IntegerOptionItem.Create(id + 2, "BrawlStock", new(1, 10, 1), 3, TabGroup.ModMainSettings, false)
            .SetValueFormat(OptionFormat.Times));
        OptArrowTime = Detail(FloatOptionItem.Create(id + 3, "BrawlArrowTime", new(0f, 600f, 15f), 120f, TabGroup.ModMainSettings, false)
            .SetValueFormat(OptionFormat.Seconds));
        OptTimeLimit = Detail(FloatOptionItem.Create(id + 4, "BrawlTimeLimit", new(30f, 900f, 30f), 180f, TabGroup.ModMainSettings, false)
            .SetValueFormat(OptionFormat.Seconds));
        OptKillCooldown = Detail(FloatOptionItem.Create(id + 5, "BrawlKillCooldown", new(2.5f, 60f, 2.5f), 10f, TabGroup.ModMainSettings, false)
            .SetValueFormat(OptionFormat.Seconds));
        OptInvincible = Detail(FloatOptionItem.Create(id + 6, "BrawlInvincible", new(0f, 10f, 0.5f), 3f, TabGroup.ModMainSettings, false)
            .SetValueFormat(OptionFormat.Seconds));
        for (int i = 0; i < MixRoles.Length; i++)
            OptMix[i] = Detail(BooleanOptionItem.Create(id + 7 + i, MixRoles[i].name, false, TabGroup.ModMainSettings, false));
    }

    /// <summary>設定を隠すか (大乱闘モードがオフの時の細かい設定)。OptionItem.IsHiddenOn から呼ぶ</summary>
    public static bool HidesOption(OptionItem option) => !Active && detailOptions.Contains(option);

    public static void SetActive(bool on) => OptActive?.SetValue(on ? 1 : 0);

    public static bool Active => OptActive?.GetBool() == true && Options.CurrentGameMode == CustomGameMode.Standard;
    public static bool InGame => Active && GameStates.IsInGame;
    public static bool IsStock => (OptRule?.GetValue() ?? 0) == 0;
    public static float KillCooldown => OptKillCooldown?.GetFloat() ?? 10f;

    /******** 試合の状態 ********/
    private static readonly Dictionary<byte, int> kills = new();
    private static readonly Dictionary<byte, int> stocks = new();
    private static readonly Dictionary<byte, float> invincibleUntil = new();
    /// <summary>始まった時刻 (イントロが終わった時。始まる前は負)</summary>
    private static float startedAt = -1f;
    private static bool arrowsOn;
    private static int lastShownSecond = -1;
    /// <summary>撃墜の演出 (最後のストックを奪った時)。全員の自分の名前の下に出す文字と、消す時刻</summary>
    private static string koText = "";
    private static float koUntil;
    private static int koStamp;

    [Attributes.GameModuleInitializer]
    public static void Init()
    {
        kills.Clear();
        stocks.Clear();
        invincibleUntil.Clear();
        startedAt = -1f;
        arrowsOn = false;
        lastShownSecond = -1;
        koText = "";
        koUntil = 0f;
        koStamp++;
    }

    private static bool Started => startedAt >= 0f;
    private static float Elapsed => Started ? Time.time - startedAt : 0f;
    private static int RemainingSeconds => Mathf.Max(0, Mathf.CeilToInt((OptTimeLimit?.GetFloat() ?? 180f) - Elapsed));

    /******** 配役 ********/
    /// <summary>配る役職を決める: 乱闘者と、設定で混ぜた役職からランダム (属性は無し)</summary>
    public static void OverrideAssignRoles(List<CustomRoles> list)
    {
        if (!Active) return;
        list.Clear();
        var pool = new List<CustomRoles> { CustomRoles.Brawler };
        for (int i = 0; i < MixRoles.Length; i++)
            if (OptMix[i]?.GetBool() == true) pool.Add(MixRoles[i].role);
        var rand = IRandom.Instance;
        for (int i = 0; i < Main.AllPlayerControls.Count(); i++)
        {
            var role = pool[rand.Next(pool.Count)];
            list.Add(role);
            // インポスター (波動砲・タンク・ブーメラン使い) どうしは攻撃し合えないので、1 人まで
            if (role.GetCustomRoleTypes() == CustomRoleTypes.Impostor) pool.RemoveAll(r => r.GetCustomRoleTypes() == CustomRoleTypes.Impostor);
        }
        Logger.Info($"大乱闘モード: {string.Join(",", list.GroupBy(r => r).Select(g => $"{g.Key}×{g.Count()}"))} ({(IsStock ? "ストック制" : "タイム制")})", "BrawlMode");
    }

    /// <summary>属性 (ラバーズなど) を外す</summary>
    public static void StripAddons()
    {
        if (!Active) return;
        foreach (var state in PlayerState.AllPlayerStates.Values) state.SubRoles.Clear();
    }

    /// <summary>イントロが終わった時: 全員をランダムな場所へ飛ばして、時計を動かす</summary>
    public static void OnIntroDestroyed()
    {
        if (!AmongUsClient.Instance.AmHost || !InGame) return;
        startedAt = Time.time;
        // 名前の横のストック・キル数 (乱闘者がいない時もあるので、役職ではなくここで登録する)
        CustomRoleManager.MarkOthers.Add(GetMark);
        CustomRoleManager.SuffixOthers.Add(GetSuffix);
        foreach (var pc in Main.AllPlayerControls)
        {
            kills[pc.PlayerId] = 0;
            stocks[pc.PlayerId] = OptStock?.GetInt() ?? 3;
        }
        _ = new LateTask(() =>
        {
            if (!InGame) return;
            foreach (var pc in Main.AllAlivePlayerControls) Respawn(pc);
            Utils.NotifyRoles(ForceLoop: true);
        }, 0.5f, "BrawlMode.Start");
    }

    /******** 会議 ********/
    /// <summary>通報・緊急ボタンを止めるか</summary>
    public static bool BlockReport(bool forced) => InGame && !forced;

    /******** キル ********/
    /// <summary>
    /// 誰かが倒されそうな時 (どの役職の攻撃でも、RpcMurderPlayer から呼ぶ)。倒すのを止めた時は true。
    /// ストックが残っていれば、ストックを 1 減らしてランダムな場所で生き返らせる。0 になった時だけ本当に死なせる
    /// </summary>
    public static bool InterceptDeath(PlayerControl caller, PlayerControl target)
    {
        if (!AmongUsClient.Instance.AmHost || !InGame || caller == null || target == null || !target.IsAlive()) return false;
        if (CustomNetObject.Is(target)) return false;
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        // 武器の役職は「相手が自分で倒れる」形でキルするので、倒した人は RealKiller から取る
        PlayerControl killer = caller != target ? caller
            : state.RealKiller.Item1 != DateTime.MinValue ? Utils.GetPlayerById(state.RealKiller.Item2) : null;
        bool button = caller != target; // キルボタンでのキル (止めると、キルクールが戻らないので入れ直す)

        if (invincibleUntil.TryGetValue(target.PlayerId, out var until) && Time.time < until)
        {
            Forget(caller, state);
            if (button) caller.SetKillCooldown(1f); // 無敵中: キルクールを少しだけ入れて、もう一度押せるようにする
            return true;
        }
        if (killer != null && killer != target) kills[killer.PlayerId] = kills.GetValueOrDefault(killer.PlayerId) + 1;
        Logger.Info($"{killer?.GetNameWithRole() ?? "(自滅)"} → {target.GetNameWithRole()} (キル {(killer == null ? 0 : kills.GetValueOrDefault(killer.PlayerId))})", "BrawlMode");

        if (IsStock)
        {
            int left = stocks.GetValueOrDefault(target.PlayerId, 0) - 1;
            stocks[target.PlayerId] = Math.Max(0, left);
            if (left <= 0)
            {
                // ストック (残機) が 0 になった: 本当に死ぬ
                PlayKO(killer ?? target, target);
                if (killer != null) Utils.NotifyRoles(SpecifyTarget: killer);
                return false;
            }
        }
        Forget(caller, state);
        if (button) caller.SetKillCooldown();
        target.KillFlash();
        Respawn(target);
        if (killer != null) Utils.NotifyRoles(SpecifyTarget: killer);
        Utils.NotifyRoles(SpecifyTarget: target);
        return true;
    }

    /// <summary>止めたキルの記録を消す (残っていると、後で本当に死んだ時に前の人が倒したことになる)</summary>
    private static void Forget(PlayerControl caller, PlayerState state)
    {
        CustomRoleManager.CheckMurderInfos.Remove(caller.PlayerId);
        state.RealKiller = (DateTime.MinValue, byte.MaxValue);
    }

    /// <summary>ランダムな湧き地点へ飛ばし、しばらく無敵にする</summary>
    private static void Respawn(PlayerControl pc)
    {
        try
        {
            RandomSpawn.SpawnMap map = (MapNames)Main.NormalOptions.MapId switch
            {
                MapNames.Skeld or MapNames.Dleks => new RandomSpawn.SkeldSpawnMap(),
                MapNames.MiraHQ => new RandomSpawn.MiraHQSpawnMap(),
                MapNames.Polus => new RandomSpawn.PolusSpawnMap(),
                MapNames.Airship => new RandomSpawn.AirshipSpawnMap(),
                MapNames.Fungle => new RandomSpawn.FungleSpawnMap(),
                _ => null,
            };
            if (map != null) map.RandomTeleport(pc);
            invincibleUntil[pc.PlayerId] = Time.time + (OptInvincible?.GetFloat() ?? 3f);
        }
        catch (Exception ex) { Logger.Exception(ex, "BrawlMode.Respawn"); }
    }

    /******** 毎フレーム (ホスト) ********/
    [HarmonyLib.HarmonyPatch(typeof(HudManager), nameof(HudManager.Update)), HarmonyLib.HarmonyPostfix]
    public static void HudUpdatePostfix()
    {
        if (!AmongUsClient.Instance.AmHost || !Started || !InGame || !GameStates.IsInTask) return;
        try
        {
            if (IsStock)
            {
                // 決めた秒数が過ぎたら、生きている人どうしに矢印を出す
                if (!arrowsOn && Elapsed >= (OptArrowTime?.GetFloat() ?? 120f))
                {
                    arrowsOn = true;
                    var alive = Main.AllAlivePlayerControls.ToArray();
                    foreach (var seer in alive)
                        foreach (var target in alive)
                            if (seer != target) TargetArrow.Add(seer.PlayerId, target.PlayerId);
                    Utils.NotifyRoles(ForceLoop: true);
                    Logger.Info("矢印を出しました", "BrawlMode");
                }
                return;
            }
            // タイム制: 1 秒ごとに、自分の名前の残り秒数を描き直す (本人の画面の本人の名前だけ)
            int sec = RemainingSeconds;
            if (sec == lastShownSecond) return;
            lastShownSecond = sec;
            foreach (var pc in Main.AllPlayerControls)
                if (!pc.AmOwner) Utils.NotifyRoles(SpecifySeer: pc, SpecifyTarget: pc);
        }
        catch (Exception ex) { Logger.Exception(ex, "BrawlMode"); }
    }

    /******** 名前の横 ********/
    /// <summary>名前の横の印 (乱闘者の役職から登録する)</summary>
    public static string GetMark(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        if (!InGame || !Started || isForMeeting) return "";
        seen ??= seer;
        if (IsStock)
        {
            if (!seen.IsAlive()) return "";
            int left = stocks.GetValueOrDefault(seen.PlayerId);
            return $" <color=#ff5c8a>♥×{left}</color>";
        }
        string killText = $" <color=#ffd84d>★{kills.GetValueOrDefault(seen.PlayerId)}</color>";
        if (seer != seen) return killText;
        int sec = RemainingSeconds;
        string color = sec <= 10 ? "#ff4040" : sec <= 30 ? "#ffb040" : "#7fe8ff";
        return $"{killText} <color={color}>⏱{sec / 60}:{sec % 60:00}</color>";
    }

    /// <summary>名前の下 (自分の名前だけ): 矢印</summary>
    public static string GetSuffix(PlayerControl seer, PlayerControl seen, bool isForMeeting)
    {
        if (!InGame || isForMeeting || (seen != null && seen != seer)) return "";
        if (koText != "") return koText;
        if (!arrowsOn) return "";
        var others = Main.AllAlivePlayerControls.Where(p => p != seer).Select(p => p.PlayerId).ToArray();
        var arrows = TargetArrow.GetArrows(seer, others);
        return arrows == "" ? "" : $"<color=#ff5c8a>{arrows}</color>";
    }

    /******** 撃墜の演出 ********/
    private const float KoTime = 2.5f;
    /// <summary>
    /// 最後のストックを奪った時 (全員の画面に出る): 画面が 3 回赤く光り、全員の名前の下に「K.O.!」が大きく出て縮み、
    /// 誰が誰を倒したかと残りの人数が出る。最後の 1 人が決まった時は「GAME SET!」を見せてから試合を終える
    /// </summary>
    private static void PlayKO(PlayerControl killer, PlayerControl target)
    {
        var stamp = ++koStamp;
        int left = Main.AllAlivePlayerControls.Count(p => p != target);
        bool last = left <= 1;
        string title = last ? "GAME SET!" : "K.O.!";
        string sub = last
            ? $"<color=#ffd84d>{killer.GetRealName()}</color> の勝ち！"
            : $"<color=#ffd84d>{killer.GetRealName()}</color> が <color=#ff5c8a>{target.GetRealName()}</color> を撃墜！  残り {left} 人";
        koUntil = Time.time + KoTime + (last ? 0.5f : 0f);
        Logger.Info($"撃墜の演出: {killer.GetRealName()} → {target.GetRealName()} (残り {left} 人)", "BrawlMode");

        // 文字: 大きな白 → 赤と金に縮む → 下に誰が誰を倒したか
        void Show(string text, float at) => _ = new LateTask(() =>
        {
            if (stamp != koStamp || !InGame) return;
            koText = text;
            Utils.NotifyRoles(ForceLoop: true);
        }, at, "BrawlMode.KO");
        Show($"<size=320%><b><color=#ffffff>{title}</color></b></size>", 0f);
        Show($"<size=260%><b><color=#ff3b6b>{title}</color></b></size>", 0.3f);
        Show($"<size=240%><b><color=#ff3b6b>{title}</color></b></size>\n<size=120%>{sub}</size>", 0.6f);
        Show("", koUntil - Time.time);

        // 画面を 3 回光らせる
        for (int i = 0; i < 3; i++)
            _ = new LateTask(() =>
            {
                if (stamp != koStamp || !InGame) return;
                foreach (var pc in Main.AllPlayerControls)
                    if (pc != null && !CustomNetObject.Is(pc)) pc.KillFlash();
            }, i * 0.25f, "BrawlMode.KOFlash");
    }

    /******** 勝ち負け ********/
    /// <summary>大乱闘中なら終わりを判定して true (ほかの終わりの判定はしない)</summary>
    public static bool CheckEnd(ref GameOverReason reason)
    {
        if (!InGame) return false;
        if (!Started) return true;
        List<byte> winners = null;
        if (IsStock)
        {
            var alive = Main.AllAlivePlayerControls.ToList();
            if (alive.Count <= 1)
            {
                if (Time.time < koUntil) return true; // 「GAME SET」を見せてから終わる
                winners = alive.Select(p => p.PlayerId).ToList();
            }
        }
        else if (RemainingSeconds <= 0)
        {
            int best = kills.Count == 0 ? 0 : kills.Values.Max();
            winners = kills.Where(kv => kv.Value == best).Select(kv => kv.Key).ToList();
        }
        if (winners == null) return true;

        if (winners.Count == 0)
        {
            CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Draw);
        }
        else
        {
            CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Brawler);
            foreach (var id in winners) CustomWinnerHolder.WinnerIds.Add(id);
        }
        reason = GameOverReason.ImpostorsByKill;
        Logger.Info($"大乱闘の終わり: 勝ち {string.Join(",", winners.Select(id => Utils.GetPlayerById(id)?.GetRealName() ?? id.ToString()))} キル数 {string.Join(",", kills.Select(kv => $"{kv.Key}:{kv.Value}"))}", "BrawlMode");
        return true;
    }
}
