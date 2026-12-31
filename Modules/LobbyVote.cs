using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;

namespace TownOfHostZero.Modules;

/// <summary>
/// ロビー投票 (TOH_Zero)
/// ・ホストが /map(マップ)か /gamerule ・ /gr(ゲームルール)で、番号付きの一覧を出す(ホストにだけ見える)
/// ・ホストが /select 1,3,5 のように番号を選ぶと、投票が始まって全員に候補が知らされる
/// ・全員が /vote 番号 で 1 票だけ投票できる(打ち直すと投票先が変わる)
/// ・ホストが /vote end か /ve で締め切り。一番票が多いものに決まり、そのまま設定に反映する(同数なら候補の中からランダム)
/// </summary>
public static class LobbyVote
{
    private enum Kind { None, Map, Rule }

    private static readonly string Title = "<color=#7fd4ff>【ロビー投票】</color>";

    /// <summary>一覧の 1 項目(表示名と、決まった時の処理)</summary>
    private sealed class Entry
    {
        public string Label;
        public Action Apply;
    }

    /// <summary>ホストが最後に出した一覧(/select で使う)</summary>
    private static Kind listedKind = Kind.None;
    private static List<Entry> listed = new();

    /// <summary>投票中の種類と候補(一覧の番号 → 項目)</summary>
    private static Kind votingKind = Kind.None;
    private static readonly SortedDictionary<int, Entry> candidates = new();
    /// <summary>投票した人 → 投票した番号</summary>
    private static readonly Dictionary<byte, int> votes = new();

    public static bool IsVoting => votingKind != Kind.None;

    private static readonly (byte id, string name)[] Maps =
    {
        (0, "スケルド"),
        (1, "ミラHQ"),
        (2, "ポーラス"),
        (4, "エアシップ"),
        (5, "ファングル"),
    };

    private static string KindName(Kind kind) => kind == Kind.Map ? "マップ" : "ゲームルール";

    private static void SendTo(PlayerControl player, string text)
        => Utils.SendMessageAutoSplit(text, true, Title, player.PlayerId);
    private static void SendAll(string text)
        => Utils.SendMessageAutoSplit(text, true, Title);

    private static bool CheckLobby(PlayerControl player)
    {
        if (GameStates.IsLobby) return true;
        SendTo(player, "ロビー投票はロビーでだけ使えます。");
        return false;
    }

    /******** ホスト: 一覧を出す ********/

    /// <summary>/map: マップの一覧を出す</summary>
    public static void ShowMaps(PlayerControl host)
    {
        if (!AmongUsClient.Instance.AmHost || !CheckLobby(host)) return;
        listed = Maps.Select(m =>
        {
            var id = m.id;
            var name = m.name;
            return new Entry { Label = name, Apply = () => SetMap(id, name) };
        }).ToList();
        listedKind = Kind.Map;
        ShowList(host);
    }

    /// <summary>/gamerule ・ /gr: ゲームルール(プリセット画面のボタン。役職をリセットは除く)の一覧を出す</summary>
    public static void ShowRules(PlayerControl host)
    {
        if (!AmongUsClient.Instance.AmHost || !CheckLobby(host)) return;
        listed = ZeroSettingUI.VoteRules()
            .Select(r => new Entry { Label = r.label, Apply = r.apply })
            .ToList();
        listedKind = Kind.Rule;
        ShowList(host);
    }

    private static void ShowList(PlayerControl host)
    {
        var sb = new StringBuilder();
        sb.Append($"{KindName(listedKind)}の一覧");
        for (int i = 0; i < listed.Count; i++)
            sb.Append($"\n{i + 1}: {listed[i].Label}");
        sb.Append("\n\n/select 番号 で投票にかけるものを選んでください(複数は , で区切る 例: /select 1,3,5 ・ 全部は /select all)");
        if (IsVoting) sb.Append($"\n<color=#ffd84d>※今の{KindName(votingKind)}投票は、選び直すと取り消しになります</color>");
        SendTo(host, sb.ToString());
    }

    /******** ホスト: 候補を選んで投票を始める ********/

    /// <summary>/select 1,3,5</summary>
    public static void Select(PlayerControl host, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || !CheckLobby(host)) return;
        if (listedKind == Kind.None || listed.Count == 0)
        {
            SendTo(host, "先に /map か /gr で一覧を出してください。");
            return;
        }
        // /select all: 一覧の全部を候補にする
        var rest = string.Join(",", args.Skip(1));
        var numbers = rest.Trim().Equals("all", StringComparison.OrdinalIgnoreCase)
            ? Enumerable.Range(1, listed.Count).ToList()
            : ParseNumbers(rest);
        if (numbers == null || numbers.Count == 0)
        {
            SendTo(host, "使い方: /select 番号(複数は , で区切る 例: /select 1,3,5 ・ 全部は /select all)");
            return;
        }
        var bad = numbers.Where(n => n < 1 || n > listed.Count).ToList();
        if (bad.Count > 0)
        {
            SendTo(host, $"{string.Join(",", bad)} は一覧にありません(1〜{listed.Count})。");
            return;
        }
        if (numbers.Count < 2)
        {
            SendTo(host, "投票にかけるものは 2 つ以上選んでください。");
            return;
        }

        votingKind = listedKind;
        candidates.Clear();
        votes.Clear();
        foreach (var n in numbers) candidates[n] = listed[n - 1];
        Logger.Info($"{KindName(votingKind)}投票を開始: {string.Join(", ", candidates.Select(c => $"{c.Key}:{c.Value.Label}"))}", nameof(LobbyVote));

        var sb = new StringBuilder();
        sb.Append($"{KindName(votingKind)}の投票を始めます！");
        foreach (var (n, e) in candidates) sb.Append($"\n{n}: {e.Label}");
        sb.Append("\n\n/vote 番号 で投票してください(1人1票。打ち直すと投票先が変わります)");
        sb.Append("\n<size=80%>先頭に /cmd を付けると、打った文が他の人に見えません</size>");
        SendAll(sb.ToString());
    }

    /// <summary>「1,3, 5」「1、3」「１，３」などを番号の一覧にする(同じ番号は 1 つに)。数字でないものがあれば null</summary>
    private static List<int> ParseNumbers(string text)
    {
        text = text.Normalize(NormalizationForm.FormKC).Replace('、', ',').Replace(' ', ',');
        var result = new List<int>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part.Trim(), out var n)) return null;
            if (!result.Contains(n)) result.Add(n);
        }
        return result;
    }

    /******** 投票 ********/

    /// <summary>/vote 番号 ・ /vote end(ホスト)</summary>
    public static void Vote(PlayerControl player, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || player == null || !CheckLobby(player)) return;
        var arg = args.Length > 1 ? args[1].Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant() : "";
        if (arg == "end")
        {
            if (player.AmOwner) End(player);
            else SendTo(player, "投票を締め切れるのはホストだけです。");
            return;
        }
        if (!IsVoting)
        {
            SendTo(player, "今は投票をしていません。");
            return;
        }
        if (!int.TryParse(arg, out var n) || !candidates.TryGetValue(n, out var entry))
        {
            SendTo(player, $"使い方: /vote 番号\n候補: {string.Join(" ・ ", candidates.Select(c => $"{c.Key}:{c.Value.Label}"))}");
            return;
        }
        bool changed = votes.TryGetValue(player.PlayerId, out var before) && before != n;
        votes[player.PlayerId] = n;
        Logger.Info($"{player.Data?.PlayerName} が {n}:{entry.Label} に投票", nameof(LobbyVote));
        SendTo(player, $"「{entry.Label}」に{(changed ? "投票先を変えました" : "投票しました")}。({VotedCount()}/{PlayerCount()}人が投票済み)");
    }

    private static IEnumerable<PlayerControl> Players
        => Main.AllPlayerControls.Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected);
    private static int PlayerCount() => Players.Count();
    /// <summary>今ロビーにいる人の票だけ数える(抜けた人の票は数えない)</summary>
    private static int VotedCount() => Players.Count(pc => votes.ContainsKey(pc.PlayerId));

    /// <summary>/vote end ・ /ve: 締め切って結果を出し、設定に反映する</summary>
    public static void End(PlayerControl host)
    {
        if (!AmongUsClient.Instance.AmHost || !CheckLobby(host)) return;
        if (!IsVoting)
        {
            SendTo(host, "今は投票をしていません。");
            return;
        }
        var kind = votingKind;
        var present = Players.Select(pc => pc.PlayerId).ToHashSet();
        var counts = candidates.Keys.ToDictionary(n => n, n => votes.Count(v => v.Value == n && present.Contains(v.Key)));

        var sb = new StringBuilder();
        sb.Append($"{KindName(kind)}の投票結果");
        foreach (var (n, e) in candidates) sb.Append($"\n{n}: {e.Label} … {counts[n]}票");

        int max = counts.Values.DefaultIfEmpty(0).Max();
        if (max <= 0)
        {
            sb.Append("\n\n誰も投票しなかったので、何も変えません。");
            Finish();
            SendAll(sb.ToString());
            return;
        }
        var top = counts.Where(c => c.Value == max).Select(c => c.Key).ToList();
        int winner = top.Count == 1 ? top[0] : top[IRandom.Instance.Next(top.Count)];
        var win = candidates[winner];
        sb.Append(top.Count == 1
            ? $"\n\n「{win.Label}」に決まりました！"
            : $"\n\n{string.Join(" ・ ", top.Select(n => candidates[n].Label))} が同じ票数だったので、ランダムで「{win.Label}」に決まりました！");
        Finish();

        try
        {
            win.Apply?.Invoke();
            if (kind == Kind.Rule) ZeroSettingUI.AfterVoteApplied();
            if (kind == Kind.Map && Options.RandomMapsMode.GetBool())
            {
                Options.RandomMapsMode.SetValue(0);
                sb.Append("\n(ランダムマップをオフにしました)");
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"投票結果の反映に失敗: {ex}", nameof(LobbyVote));
            sb.Append("\n<color=#ff6060>設定への反映に失敗しました。ホストが手で変えてください。</color>");
        }
        Logger.Info($"{KindName(kind)}投票の結果: {winner}:{win.Label} ({max}票)", nameof(LobbyVote));
        SendAll(sb.ToString());
    }

    private static void Finish()
    {
        votingKind = Kind.None;
        candidates.Clear();
        votes.Clear();
    }

    /// <summary>試合が始まる時などに、途中の投票を消す</summary>
    public static void Reset()
    {
        Finish();
        listedKind = Kind.None;
        listed = new();
    }

    private static void SetMap(byte id, string name)
    {
        if (Main.NormalOptions == null) return;
        // 今の設定だけを書き換えると、本編のマップ選び(保存されたホストの設定・ロビーの絵・設定画面の選択)とずれて、
        // 後からホストが手でマップを変えられなくなる。本編がマップを選んだ時と同じ所を全部そろえる
        var gom = GameOptionsManager.Instance;
        Main.NormalOptions.MapId = id;
        try
        {
            gom.CurrentGameOptions?.SetByte(ByteOptionNames.MapId, id);
            if (gom.GameHostOptions != null)
            {
                gom.GameHostOptions.SetByte(ByteOptionNames.MapId, id);
                gom.SaveNormalHostOptions();
            }
        }
        catch (Exception ex) { Logger.Swallowed(ex); }
        try { GameStartManager.Instance?.UpdateMapImage((MapNames)id); }
        catch (Exception ex) { Logger.Swallowed(ex); }
        // 設定画面が開いていたら、マップの選択もそろえる
        try
        {
            foreach (var picker in UnityEngine.Object.FindObjectsOfType<GameOptionsMapPicker>())
                picker.SelectMap(id);
        }
        catch (Exception ex) { Logger.Swallowed(ex); }
        GameManager.Instance?.LogicOptions?.SyncOptions();
        Logger.Info($"マップを {name}({id}) にした(ホストの保存設定・ロビーの絵もそろえた)", nameof(LobbyVote));
    }
}
