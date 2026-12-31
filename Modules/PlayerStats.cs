using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 統計 (TOH_Zero)
/// ・本編の「統計」はホストの PC にしか出ないので、MOD で参加者ごとの戦績を数える。ホストの PC に保存する(フレンドコードごと。役職図鑑と同じキー)
/// ・試合が終わった時に、最後まで部屋にいた人の分を足す。引き分け(/end などで止めた試合)と、4 人未満の試合は数えない
/// ・/stats と打つと、自分の統計が本人にだけ出る
/// ・統計が一定の数を超えると称号がもらえる(Awards.Defs の Stats〇〇)。条件はわざと難しめ
/// 数える物を増やす時は、Keys に足して OnGameEnd で数え、Show に表示を足す(保存は名前つきなので前のデータはそのまま読める)
/// </summary>
public static class PlayerStats
{
    private static readonly string FilePath = "./TOHZ_DATA/PlayerStats.txt";
    private static readonly string Title = "<color=#7fd4ff>【統計】</color>";
    /// <summary>数える試合の最低人数(1人・2人のテストで称号が取れないように)</summary>
    private const int MinPlayers = 4;

    /// <summary>保存に使う名前(変えない)</summary>
    private static class Keys
    {
        public const string Games = "games";
        public const string Wins = "wins";
        public const string CrewGames = "crewGames";
        public const string CrewWins = "crewWins";
        public const string ImpGames = "impGames";
        public const string ImpWins = "impWins";
        public const string NeuGames = "neuGames";
        public const string NeuWins = "neuWins";
        public const string Kills = "kills";
        public const string MaxKills = "maxKills";       // 1試合の最多キル
        public const string Deaths = "deaths";           // 死んだ試合(キル・追放・自滅すべて)
        public const string Killed = "killed";           // キルされた
        public const string Exiled = "exiled";           // 追放された
        public const string Survived = "survived";       // 最後まで生き残った試合
        public const string Tasks = "tasks";             // 終えたタスクの数
        public const string Streak = "streak";           // 今の連勝
        public const string BestStreak = "bestStreak";   // 最高の連勝
    }

    private static OptionItem OptEnabled;
    /// <summary>役職図鑑の設定のまとまりの中に置く(RoleCollection.SetupCustomOption から呼ぶ)</summary>
    public static void SetupCustomOption(int id)
    {
        OptEnabled = BooleanOptionItem.Create(id, "PlayerStatsEnabled", true, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.All);
        MatchHighlights.SetupCustomOption(id + 1);
    }
    public static bool Enabled => OptEnabled?.GetBool() ?? true;

    private sealed class Entry
    {
        public string Name = "";
        public readonly Dictionary<string, int> Values = new();
        public int this[string key]
        {
            get => Values.TryGetValue(key, out var v) ? v : 0;
            set => Values[key] = value;
        }
    }
    private static Dictionary<string, Entry> entries;

    /******** 保存 ********/

    private static void EnsureLoaded()
    {
        if (entries != null) return;
        entries = new();
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                // キー<TAB>名前<TAB>名前=数,名前=数,...
                var parts = line.Split('\t');
                if (parts.Length < 3 || parts[0] == "") continue;
                var e = new Entry { Name = parts[1] };
                foreach (var kv in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = kv.Split('=');
                    if (p.Length == 2 && int.TryParse(p[1], out var v)) e[p[0]] = v;
                }
                entries[parts[0]] = e;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"統計の読み込みに失敗: {ex.Message}", nameof(PlayerStats));
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            File.WriteAllLines(FilePath, entries.Select(kv =>
                $"{kv.Key}\t{kv.Value.Name.Replace('\t', ' ')}\t{string.Join(",", kv.Value.Values.Select(v => $"{v.Key}={v.Value}"))}"));
            Logger.Info($"統計を保存 ({entries.Count}人分)", nameof(PlayerStats));
        }
        catch (Exception ex)
        {
            Logger.Warn($"統計の保存に失敗: {ex.Message}", nameof(PlayerStats));
        }
    }

    /******** 試合の始め: 人を覚える ********/

    /// <summary>この試合の参加者のキー。試合の終わりにはクライアントから引けないことがあるので、始めに覚えておく</summary>
    private static readonly Dictionary<byte, string> keysThisGame = new();

    /// <summary>役職が配られた直後に呼ぶ(ホスト)</summary>
    public static void OnRolesAssigned()
    {
        ReplayLog.Start();
        keysThisGame.Clear();
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (var pc in Main.AllPlayerControls)
        {
            var key = RoleCollection.KeyOf(pc);
            if (key != null) keysThisGame[pc.PlayerId] = key;
        }
    }

    /******** 試合の終わり: 数える ********/

    /// <summary>試合が終わって勝った人(Main.winnerList)が決まった後に呼ぶ(ホスト)</summary>
    public static void OnGameEnd()
    {
        if (!AmongUsClient.Instance.AmHost || !Enabled) return;
        try
        {
            if (Options.CurrentGameMode != CustomGameMode.Standard) return;
            if (CustomWinnerHolder.WinnerTeam is CustomWinner.Draw or CustomWinner.None) return;
            var players = Main.AllPlayerControls
                .Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected && !CustomNetObject.Is(pc))
                .ToList();
            if (players.Count < MinPlayers)
            {
                Logger.Info($"{players.Count}人の試合なので統計に数えない", nameof(PlayerStats));
                return;
            }
            EnsureLoaded();
            int recorded = 0;
            foreach (var pc in players)
            {
                var state = PlayerState.GetByPlayerId(pc.PlayerId);
                if (state == null) continue;
                var role = state.GetNowMainRole();
                if (role == CustomRoles.GM) continue;
                var key = keysThisGame.TryGetValue(pc.PlayerId, out var k) ? k : RoleCollection.KeyOf(pc);
                if (key == null)
                {
                    Logger.Warn($"{RoleCollection.PlainName(pc)} のフレンドコードが取れないので数えない", nameof(PlayerStats));
                    continue;
                }
                if (!entries.TryGetValue(key, out var e)) entries[key] = e = new Entry();
                e.Name = RoleCollection.PlainName(pc);
                recorded++;

                bool win = Main.winnerList.Contains(pc.PlayerId);
                e[Keys.Games]++;
                if (win) e[Keys.Wins]++;
                var (games, wins) = role.IsImpostorTeam() ? (Keys.ImpGames, Keys.ImpWins)
                    : role.IsNeutral() ? (Keys.NeuGames, Keys.NeuWins)
                    : (Keys.CrewGames, Keys.CrewWins);
                e[games]++;
                if (win) e[wins]++;
                // 役職ごと (/me の「一番勝てる役職」用)
                e[RoleGamesKey(role)]++;
                if (win) e[RoleWinsKey(role)]++;

                int kills = state.GetKillCount(ExcludeSelfKill: true);
                e[Keys.Kills] += kills;
                e[Keys.MaxKills] = Math.Max(e[Keys.MaxKills], kills);

                if (state.IsDead)
                {
                    e[Keys.Deaths]++;
                    var killer = state.GetRealKiller();
                    if (state.DeathReason == CustomDeathReason.Vote) e[Keys.Exiled]++;
                    else if (killer != byte.MaxValue && killer != pc.PlayerId) e[Keys.Killed]++;
                }
                else e[Keys.Survived]++;

                if (state.taskState != null && state.taskState.hasTasks)
                    e[Keys.Tasks] += Math.Max(0, state.taskState.CompletedTasksCount);

                if (win)
                {
                    e[Keys.Streak]++;
                    e[Keys.BestStreak] = Math.Max(e[Keys.BestStreak], e[Keys.Streak]);
                }
                else e[Keys.Streak] = 0;

                GrantAwards(key, e);
            }
            Save();
            Logger.Info($"{recorded}/{players.Count}人の統計を記録", nameof(PlayerStats));
        }
        catch (Exception ex)
        {
            Logger.Warn($"統計の記録に失敗: {ex}", nameof(PlayerStats));
        }
    }

    /******** 称号 ********/

    /// <summary>統計でもらえる称号(Awards.Defs の Id, 条件)。条件はわざと難しめ</summary>
    private static readonly (string id, Func<Entry, bool> ok)[] AwardRules =
    {
        ("StatsVeteran",   e => e[Keys.Games] >= 500),
        ("StatsResident",  e => e[Keys.Games] >= 2000),
        ("StatsWinner",    e => e[Keys.Wins] >= 300),
        ("StatsStreak",    e => e[Keys.BestStreak] >= 10),
        ("StatsCrew",      e => e[Keys.CrewWins] >= 300),
        ("StatsImpostor",  e => e[Keys.ImpWins] >= 150),
        ("StatsNeutral",   e => e[Keys.NeuWins] >= 50),
        ("StatsTriad",     e => e[Keys.CrewWins] >= 100 && e[Keys.ImpWins] >= 100 && e[Keys.NeuWins] >= 100),
        ("StatsKiller",    e => e[Keys.Kills] >= 300),
        ("StatsMassacre",  e => e[Keys.MaxKills] >= 6),
        ("StatsSurvivor",  e => e[Keys.Survived] >= 300),
        ("StatsWorker",    e => e[Keys.Tasks] >= 3000),
        ("StatsExiled",    e => e[Keys.Exiled] >= 100),
    };

    private static void GrantAwards(string key, Entry e)
    {
        if (!RoleCollection.AwardsEnabled) return;
        foreach (var (id, ok) in AwardRules)
            if (ok(e)) Awards.Grant(key, e.Name, id);
    }

    /// <summary>統計でもらえる称号を確かめて渡す(/award ・ /stats で呼ぶ。前から条件を満たしていた人にも渡す)</summary>
    public static void CheckAwards(PlayerControl pc)
    {
        if (!AmongUsClient.Instance.AmHost || !RoleCollection.AwardsEnabled) return;
        EnsureLoaded();
        var key = RoleCollection.KeyOf(pc);
        if (key != null && entries.TryGetValue(key, out var e)) GrantAwards(key, e);
    }

    /// <summary>役職ごとの試合数と勝った数 (全員分を足した物。/rb 用)</summary>
    public static List<(CustomRoles role, int games, int wins)> RoleTotals()
    {
        EnsureLoaded();
        return Enum.GetValues<CustomRoles>().Distinct()
            .Select(r => (r, entries.Values.Sum(e => e[RoleGamesKey(r)]), entries.Values.Sum(e => e[RoleWinsKey(r)])))
            .Where(x => x.Item2 > 0).ToList();
    }

    private static string RoleGamesKey(CustomRoles role) => $"r.{role}.g";
    private static string RoleWinsKey(CustomRoles role) => $"r.{role}.w";

    /******** /me ********/

    /// <summary>一番勝てる役職を選ぶのに要る、その役職の最低試合数</summary>
    private const int BestRoleMinGames = 3;

    /// <summary>/me: 自分の成績カード (統計・一番勝てる役職・図鑑・称号を 1 枚で。本人にだけ)</summary>
    public static void ShowCard(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        var key = RoleCollection.KeyOf(player);
        if (key == null)
        {
            Utils.SendMessageAutoSplit("フレンドコードが取れないため、成績を記録できません。", true, Title, player.PlayerId);
            return;
        }
        EnsureLoaded();
        entries.TryGetValue(key, out var e);
        const string Num = "#ffd84d";
        string N(int v) => $"<color={Num}>{v}</color>";
        var sb = new StringBuilder();
        sb.Append($"<size=120%>{RoleCollection.PlainName(player)} さんの成績カード</size>");
        if (!Enabled) sb.Append("\n(統計はオフになっています)");
        else if (e == null || e[Keys.Games] == 0) sb.Append($"\nまだ試合の記録がありません ({MinPlayers}人以上の試合を終えると数え始めます)");
        else
        {
            var rate = e[Keys.Wins] * 100.0 / e[Keys.Games];
            sb.Append($"\n{N(e[Keys.Games])} 試合・{N(e[Keys.Wins])} 勝・勝率 <color={Num}>{rate:0}%</color>");
            sb.Append($"\n最高 {N(e[Keys.BestStreak])} 連勝・キル {N(e[Keys.Kills])}・生き残り {N(e[Keys.Survived])}");
            // 一番勝てる役職: 3 試合以上した役職の中で勝率が一番高いもの (同じなら試合の多い方)
            var best = Enum.GetValues<CustomRoles>()
                .Select(r => (r, g: e[RoleGamesKey(r)], w: e[RoleWinsKey(r)]))
                .Where(x => x.g >= BestRoleMinGames)
                .OrderByDescending(x => (double)x.w / x.g).ThenByDescending(x => x.g)
                .FirstOrDefault();
            sb.Append(best.g > 0
                ? $"\n一番勝てる役職 … {Utils.ColorString(Utils.GetRoleColor(best.r), Utils.GetRoleName(best.r))} ({best.g} 試合 {best.w} 勝・{best.w * 100 / best.g}%)"
                : $"\n一番勝てる役職 … まだ (同じ役職で {BestRoleMinGames} 試合以上すると出ます)");
        }
        var (got, total) = RoleCollection.CountOf(player);
        sb.Append($"\n役職図鑑 {N(got)}/{total}");
        var (awards, awardsTotal) = Awards.CountOf(key);
        sb.Append($"　称号 {N(awards)}/{awardsTotal}");
        sb.Append("\n\n<size=80%><color=#aaaaaa>くわしくは /stats ・ /rc ・ /award</color></size>");
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }

    /******** /stats ********/

    /// <summary>/stats: 自分の統計(本人にだけ)</summary>
    public static void Show(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!Enabled)
        {
            Utils.SendMessageAutoSplit("統計はオフになっています。", true, Title, player.PlayerId);
            return;
        }
        EnsureLoaded();
        var key = RoleCollection.KeyOf(player);
        if (key == null)
        {
            Utils.SendMessageAutoSplit("フレンドコードが取れないため、統計を記録できません。", true, Title, player.PlayerId);
            return;
        }
        CheckAwards(player);
        if (GameStates.IsLobby && Awards.HasPending) Awards.SendPendingNotices();
        if (!entries.TryGetValue(key, out var e) || e[Keys.Games] == 0)
        {
            Utils.SendMessageAutoSplit($"{RoleCollection.PlainName(player)} さんの統計はまだありません。\n({MinPlayers}人以上の試合を終えると数え始めます)", true, Title, player.PlayerId);
            return;
        }

        static string Rate(int wins, int games) => games == 0 ? "-" : $"{wins * 100.0 / games:0.0}%";
        const string Num = "#ffd84d";
        string N(int v) => $"<color={Num}>{v}</color>";
        var sb = new StringBuilder();
        sb.Append($"{RoleCollection.PlainName(player)} さんの統計");
        sb.Append($"\n試合 {N(e[Keys.Games])}　勝利 {N(e[Keys.Wins])}　勝率 {Rate(e[Keys.Wins], e[Keys.Games])}");
        sb.Append($"\n<color=#8cffff>クルー陣営</color> {e[Keys.CrewGames]}試合 {e[Keys.CrewWins]}勝 ({Rate(e[Keys.CrewWins], e[Keys.CrewGames])})");
        sb.Append($"\n<color=#ff1919>インポスター陣営</color> {e[Keys.ImpGames]}試合 {e[Keys.ImpWins]}勝 ({Rate(e[Keys.ImpWins], e[Keys.ImpGames])})");
        sb.Append($"\n<color=#b0b0b0>第三陣営</color> {e[Keys.NeuGames]}試合 {e[Keys.NeuWins]}勝 ({Rate(e[Keys.NeuWins], e[Keys.NeuGames])})");
        sb.Append($"\n連勝 {N(e[Keys.Streak])}　最高 {N(e[Keys.BestStreak])} 連勝");
        sb.Append($"\nキル {N(e[Keys.Kills])}　1試合の最多 {N(e[Keys.MaxKills])}");
        sb.Append($"\n死亡 {N(e[Keys.Deaths])}　(キルされた {e[Keys.Killed]}・追放 {e[Keys.Exiled]})");
        sb.Append($"\n生き残った試合 {N(e[Keys.Survived])}");
        sb.Append($"\n終えたタスク {N(e[Keys.Tasks])}");
        sb.Append("\n\n<size=80%><color=#aaaaaa>統計で取れる称号もあります(/award)</color></size>");
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }
}
