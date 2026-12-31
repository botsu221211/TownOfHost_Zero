using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Modules;

/// <summary>
/// 役職図鑑 (TOH_Zero)
/// ・試合の始めに配られた役職(メインの役職)を、その人の図鑑に登録する。図鑑はホストの PC に保存する(フレンドコードごと)
/// ・初めて引いた役職は、本人にだけ知らせる(最初の会議の始め。会議が無いまま終わった時はロビーに戻った後)
/// ・ロビーで /rc(/rolecollection ・ /roles collection)と打つと、自分が引いた役職の一覧が出る。/rc i のように陣営で絞り込める
/// ・図鑑が 10 個ごとに埋まった人がいたら、試合の後(試合結果の後)に全員に知らせる。100 個ごとは特別な色
/// </summary>
public static class RoleCollection
{
    private static readonly string FilePath = "./TOHZ_DATA/RoleCollection.txt";
    private static readonly string Title = "<color=#ffb7d5>【役職図鑑】</color>";
    private const string NumberColor = "#ffd84d";       // 10 個ごとの数字の色
    private const string HundredColor = "#ff5ce1";      // 100 個ごとの数字の色
    private const string NewRoleColor = "#7dffa8";

    private sealed class Entry
    {
        public string Name = "";
        public readonly HashSet<CustomRoles> Roles = new();
    }
    private static Dictionary<string, Entry> entries;

    /// <summary>まだ本人に知らせていない「初めて引いた役職」(プレイヤーID → 役職)</summary>
    /// <summary>初めて引いた役職のお知らせ待ち (プレイヤーID → 役職と図鑑のキー)。ロビーでは ID が別の人に使い回されるので、キーで本人か確かめる</summary>
    private static readonly Dictionary<byte, (CustomRoles role, string key)> pendingNew = new();
    /// <summary>試合の後に全員に知らせる「図鑑を〇個埋めた」(名前, 数)</summary>
    private static readonly List<(string name, int count)> pendingMilestones = new();
    private static bool lobbyNoticeScheduled;

    /******** 設定(MOD の設定の「役職図鑑」の欄) ********/

    private static OptionItem OptEnabled;
    private static OptionItem OptNotifyNew;
    private static OptionItem OptMilestoneEvery;
    private static OptionItem OptUseInGame;
    private static OptionItem OptAwards;
    private static OptionItem OptAwardsAnnounce;

    public static void SetupCustomOption(int id)
    {
        TextOptionItem.Create(id, "Head.RoleCollection", TabGroup.ModMainSettings)
            .SetColor(new UnityEngine.Color32(255, 183, 213, 255))
            .SetGameMode(CustomGameMode.All);
        OptEnabled = BooleanOptionItem.Create(id + 1, "RoleCollectionEnabled", true, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.All);
        OptNotifyNew = BooleanOptionItem.Create(id + 2, "RoleCollectionNotifyNew", true, TabGroup.ModMainSettings, false)
            .SetParent(OptEnabled).SetGameMode(CustomGameMode.All);
        OptMilestoneEvery = IntegerOptionItem.Create(id + 3, "RoleCollectionMilestoneEvery", new(0, 100, 5), 10, TabGroup.ModMainSettings, false)
            .SetValueFormat(OptionFormat.Pieces)
            .SetParent(OptEnabled).SetGameMode(CustomGameMode.All);
        OptUseInGame = BooleanOptionItem.Create(id + 4, "RoleCollectionUseInGame", false, TabGroup.ModMainSettings, false)
            .SetParent(OptEnabled).SetGameMode(CustomGameMode.All);
        OptAwards = BooleanOptionItem.Create(id + 5, "AwardsEnabled", true, TabGroup.ModMainSettings, false)
            .SetParent(OptEnabled).SetGameMode(CustomGameMode.All);
        OptAwardsAnnounce = BooleanOptionItem.Create(id + 6, "AwardsAnnounce", true, TabGroup.ModMainSettings, false)
            .SetParent(OptAwards).SetGameMode(CustomGameMode.All);
        PlayerStats.SetupCustomOption(id + 7);
    }
    public static bool Enabled => OptEnabled?.GetBool() ?? true;
    private static bool NotifyNew => OptNotifyNew?.GetBool() ?? true;
    /// <summary>全員に知らせる図鑑の数(〇個ごと)。0 なら知らせない</summary>
    private static int MilestoneEvery => OptMilestoneEvery?.GetInt() ?? 10;
    public static bool AwardsEnabled => Enabled && (OptAwards?.GetBool() ?? true);
    public static bool AwardsAnnounce => OptAwardsAnnounce?.GetBool() ?? true;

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
                // キー<TAB>名前<TAB>役職,役職,...
                var parts = line.Split('\t');
                if (parts.Length < 3 || parts[0] == "") continue;
                var e = new Entry { Name = parts[1] };
                foreach (var r in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
                    if (Enum.TryParse<CustomRoles>(r, out var role)) e.Roles.Add(role);
                entries[parts[0]] = e;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"図鑑の読み込みに失敗: {ex.Message}", nameof(RoleCollection));
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            var lines = entries.Select(kv =>
                $"{kv.Key}\t{kv.Value.Name.Replace('\t', ' ')}\t{string.Join(",", kv.Value.Roles.Select(r => r.ToString()))}");
            File.WriteAllLines(FilePath, lines);
            Logger.Info($"図鑑を保存 ({entries.Count}人分)", nameof(RoleCollection));
        }
        catch (Exception ex)
        {
            Logger.Warn($"図鑑の保存に失敗: {ex.Message}", nameof(RoleCollection));
        }
    }

    /// <summary>その人の図鑑のキー(フレンドコード。無ければ PUID。どちらも無ければ登録しない)</summary>
    public static string KeyOf(PlayerControl pc)
    {
        if (pc == null) return null;
        // 番号(PlayerId)は抜けた人から次の人に使い回されるので、まず本人そのもので探す
        var client = AmongUsClient.Instance.allClients.ToArray().FirstOrDefault(c => c != null && c.Character != null && c.Character == pc) ?? pc.GetClient();
        var fc = client?.FriendCode;
        if (!string.IsNullOrWhiteSpace(fc)) return "FC:" + fc.Trim().Replace(':', '#').ToUpperInvariant();
        var puid = client?.ProductUserId;
        if (!string.IsNullOrWhiteSpace(puid)) return "PUID:" + puid.Trim();
        // 試合の終わりなどでクライアントから引けない時は、プレイヤーの情報から取る
        fc = pc?.Data?.FriendCode;
        if (!string.IsNullOrWhiteSpace(fc)) return "FC:" + fc.Trim().Replace(':', '#').ToUpperInvariant();
        puid = pc?.Data?.Puid;
        if (!string.IsNullOrWhiteSpace(puid)) return "PUID:" + puid.Trim();
        return null;
    }

    public static string PlainName(PlayerControl pc)
    {
        if (pc == null) return "";
        // AllPlayerNames は前の試合の「番号 → 名前」。ロビーでは番号が別の人のものになっているので使わない
        if (GameStates.IsLobby)
        {
            if (!pc.AmOwner) return Moderator.PlainName(pc);
            return string.IsNullOrEmpty(Main.nickName) ? AmongUs.Data.DataManager.player.Customization.Name : Main.nickName; // ホストの名前には部屋の表示が付いている
        }
        if (Main.AllPlayerNames != null && Main.AllPlayerNames.TryGetValue(pc.PlayerId, out var n) && !string.IsNullOrEmpty(n)) return n;
        return pc.Data?.PlayerName ?? "";
    }

    /// <summary>
    /// 送る順番を待っている個人あてのメッセージを捨てる (番号を引き継いだ別の人に届かないように)。
    /// id を指定しなければ全員分 (試合の後にロビーに戻ると、番号が振り直されるため)
    /// </summary>
    public static void DropPrivateMessages(byte id = byte.MaxValue)
    {
        for (int i = Main.MessagesToSend.Count - 1; i >= 0; i--)
        {
            var to = Main.MessagesToSend[i].Item2;
            if (to != byte.MaxValue && (id == byte.MaxValue || to == id)) Main.MessagesToSend.RemoveAt(i);
        }
    }

    /******** 図鑑に載る役職 ********/

    private static HashSet<CustomRoles> allRoles;
    /// <summary>図鑑に載る役職(メインの役職。コンビの親(シグナル&コーリングなど)と属性は除く)</summary>
    private static HashSet<CustomRoles> AllRoles
        => allRoles ??= CustomRoleManager.AllRolesInfo
            .Where(kv => kv.Value.CustomRoleType != CustomRoleTypes.Unit && !kv.Key.IsAddOn() && !kv.Key.IsOtherAddOn()
                && kv.Key is not CustomRoles.GM and not CustomRoles.HASFox and not CustomRoles.HASTroll
                && !Modules.JokeRoles.IsRetired(kv.Key))
            .Select(kv => kv.Key)
            .ToHashSet();

    private static Dictionary<CustomRoles, TabGroup> unitMembers;
    /// <summary>役職の陣営(/rc の絞り込みと見出し用)。コンビの役職(シグナル・コーリングなど)はコンビ</summary>
    internal static TabGroup TeamOf(CustomRoles role)
    {
        if (unitMembers == null)
        {
            unitMembers = new();
            foreach (var info in CustomRoleManager.AllRolesInfo.Values.Where(i => i.CustomRoleType == CustomRoleTypes.Unit))
                foreach (var r in info.AssignInfo?.AssignUnitRoles ?? Array.Empty<CustomRoles>())
                    unitMembers[r] = TabGroup.UnitRoles;
        }
        if (unitMembers.ContainsKey(role)) return TabGroup.UnitRoles;
        return role.GetRoleInfo()?.CustomRoleType switch
        {
            CustomRoleTypes.Impostor => TabGroup.ImpostorRoles,
            CustomRoleTypes.Madmate => TabGroup.MadmateRoles,
            CustomRoleTypes.Neutral => TabGroup.NeutralRoles,
            _ => TabGroup.CrewmateRoles,
        };
    }
    private static readonly (TabGroup tab, string name, string color)[] Teams =
    {
        (TabGroup.ImpostorRoles, "インポスター", "#ff1919"),
        (TabGroup.MadmateRoles, "マッドメイト", "#ff4500"),
        (TabGroup.CrewmateRoles, "クルーメイト", "#8cffff"),
        (TabGroup.NeutralRoles, "第三陣営", "#ffa500"),
        (TabGroup.UnitRoles, "コンビ", "#ffffff"),
    };

    /// <summary>役職を 4 つずつ改行して並べる。色は変わった時だけ付ける (1 行が長いと、ゲームが前の方を削ってしまう)</summary>
    private static string RoleLines(List<CustomRoles> roles) => string.Join("\n", roles.Chunk(4).Select(row =>
    {
        var sb = new StringBuilder();
        string last = null;
        foreach (var role in row)
        {
            if (sb.Length > 0) sb.Append(" ・ ");
            var color = UnityEngine.ColorUtility.ToHtmlStringRGB(Utils.GetRoleColor(role));
            if (color != last) sb.Append(last == null ? "" : "</color>").Append($"<color=#{color}>");
            last = color;
            sb.Append(Utils.GetRoleName(role));
        }
        return sb.Append("</color>").ToString();
    }));
    private static string ColoredRole(CustomRoles role) => Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role));
    private static string CountText(int count)
        => $"<color={(count % 100 == 0 ? HundredColor : NumberColor)}>{count}</color>";

    /******** 試合の始め: 登録 ********/

    /// <summary>役職が配られた直後に呼ぶ(ホスト)</summary>
    public static void OnRolesAssigned()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        pendingNew.Clear();
        if (!Enabled) return;
        try
        {
            EnsureLoaded();
            bool changed = false;
            foreach (var pc in Main.AllPlayerControls)
            {
                if (pc == null || pc.Data == null || pc.Data.Disconnected) continue;
                var role = pc.GetCustomRole();
                if (!AllRoles.Contains(role)) continue;
                var key = KeyOf(pc);
                if (key == null)
                {
                    Logger.Warn($"{PlainName(pc)} のフレンドコードが取れないので図鑑に登録しない", nameof(RoleCollection));
                    continue;
                }
                if (!entries.TryGetValue(key, out var e)) entries[key] = e = new Entry();
                e.Name = PlainName(pc);
                if (!e.Roles.Add(role))
                {
                    CheckAwards(pc);
                    continue;
                }
                changed = true;
                // 覚醒役職は、本人がまだ知らないので知らせない(図鑑には登録する)
                if (NotifyNew && pc.GetRoleClass() is not Roles.Core.Interfaces.IAwakeningRole) pendingNew[pc.PlayerId] = (role, key);
                var count = e.Roles.Count(r => AllRoles.Contains(r));
                Logger.Info($"{e.Name} の図鑑に {role} を登録 ({count}個)", nameof(RoleCollection));
                if (MilestoneEvery > 0 && count % MilestoneEvery == 0) pendingMilestones.Add((e.Name, count));
                if (count >= ZeroDoctorCount && AwardsEnabled) Awards.Grant(key, e.Name, "ZeroDoctor");
            }
            if (changed) Save();
        }
        catch (Exception ex)
        {
            Logger.Warn($"図鑑の登録に失敗: {ex}", nameof(RoleCollection));
        }
    }

    /// <summary>称号「Zero博士」がもらえる図鑑の数</summary>
    private const int ZeroDoctorCount = 100;

    /// <summary>図鑑でもらえる称号を確かめて渡す(前から条件を満たしていた人にも渡すため、毎試合と /award で呼ぶ)</summary>
    public static void CheckAwards(PlayerControl pc)
    {
        if (!AmongUsClient.Instance.AmHost || !AwardsEnabled) return;
        EnsureLoaded();
        var key = KeyOf(pc);
        if (key == null || !entries.TryGetValue(key, out var e)) return;
        if (e.Roles.Count(r => AllRoles.Contains(r)) >= ZeroDoctorCount)
            Awards.Grant(key, PlainName(pc), "ZeroDoctor");
    }

    /// <summary>初めて引いた役職を本人に知らせる(最初の会議の始め・ロビーに戻った後)</summary>
    public static void SendNewRoleNotices()
    {
        if (!AmongUsClient.Instance.AmHost || pendingNew.Count == 0) return;
        EnsureLoaded();
        foreach (var (id, (role, savedKey)) in pendingNew.ToArray())
        {
            var pc = Utils.GetPlayerById(id);
            if (pc == null || pc.Data == null || pc.Data.Disconnected) continue;
            var key = KeyOf(pc);
            if (key != savedKey)
            {
                // 引いた人が抜けて、同じ ID に別の人が入っている (その人に別人の図鑑を見せない)
                Logger.Info($"{PlainName(pc)} は {role} を引いた人と別人なので、初めての役職のお知らせを出さない", nameof(RoleCollection));
                continue;
            }
            int count = key != null && entries.TryGetValue(key, out var e) ? e.Roles.Count(r => AllRoles.Contains(r)) : 0;
            Utils.SendMessageAutoSplit(
                $"<color={NewRoleColor}>NEW!</color> 初めての役職を図鑑に登録しました！\n「{ColoredRole(role)}」\n\n図鑑: {count}/{AllRoles.Count}　(ロビーで /rc で見られます)",
                true, Title, id);
        }
        pendingNew.Clear();
    }

    /// <summary>ホストがロビーに戻った時に呼ぶ。試合結果の後に、まだのお知らせと「図鑑を〇個埋めた」を出す</summary>
    public static void OnHostReturnedToLobby()
    {
        if (!AmongUsClient.Instance.AmHost || lobbyNoticeScheduled) return;
        if (pendingNew.Count == 0 && pendingMilestones.Count == 0 && !Awards.HasPending) return;
        lobbyNoticeScheduled = true;
        // 試合結果(入ってきた人ごとに 3 秒後)・キルログの後になるよう待つ
        _ = new LateTask(() =>
        {
            lobbyNoticeScheduled = false;
            if (!GameStates.IsLobby) return;
            SendNewRoleNotices();
            foreach (var (name, count) in pendingMilestones)
            {
                var big = count % 100 == 0;
                var text = big
                    ? $"<size=130%>{name}さんが役職図鑑を {CountText(count)} 個埋めました！！</size>\nおめでとうございます！"
                    : $"{name}さんが役職図鑑を {CountText(count)} 個埋めました！";
                Utils.SendMessageAutoSplit(text, true, Title);
                Logger.Info($"図鑑の達成: {name} {count}個", nameof(RoleCollection));
            }
            pendingMilestones.Clear();
            // 称号を獲得した人(全員に知らせる)
            Awards.SendPendingNotices();
        }, 8f, "RoleCollection.LobbyNotice");
    }

    /******** /rc ********/

    /// <summary>その人の図鑑の数 (/me 用)</summary>
    public static (int got, int total) CountOf(PlayerControl pc)
    {
        EnsureLoaded();
        var key = KeyOf(pc);
        var got = key != null && entries.TryGetValue(key, out var e) ? e.Roles.Count(r => AllRoles.Contains(r)) : 0;
        return (got, AllRoles.Count);
    }

    /// <summary>/rc [陣営]: 自分が引いた役職の一覧(ロビーのみ・本人にだけ)</summary>
    public static void Show(PlayerControl player, string filterArg)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!Enabled)
        {
            Utils.SendMessageAutoSplit("役職図鑑はオフになっています。", true, Title, player.PlayerId);
            return;
        }
        if (!GameStates.IsLobby && !(OptUseInGame?.GetBool() ?? false))
        {
            Utils.SendMessageAutoSplit("/rc はロビーでだけ使えます。", true, Title, player.PlayerId);
            return;
        }
        var filter = string.IsNullOrWhiteSpace(filterArg) ? null : Utils.ParseTeamFilter(filterArg);
        if (!string.IsNullOrWhiteSpace(filterArg) && (filter == null || filter == TabGroup.Addons))
        {
            Utils.SendMessageAutoSplit("陣営は I(インポスター) M(マッド) C(クルー) N(第三陣営) U(コンビ) で指定してください。(例) /rc c", true, Title, player.PlayerId);
            return;
        }
        EnsureLoaded();
        var key = KeyOf(player);
        var mine = key != null && entries.TryGetValue(key, out var e)
            ? e.Roles.Where(r => AllRoles.Contains(r)).ToHashSet()
            : new HashSet<CustomRoles>();

        var sb = new StringBuilder();
        sb.Append($"{PlainName(player)} さんの図鑑　{mine.Count}/{AllRoles.Count}");
        foreach (var (tab, name, color) in Teams)
        {
            if (filter != null && filter != tab) continue;
            var total = AllRoles.Count(r => TeamOf(r) == tab);
            var got = mine.Where(r => TeamOf(r) == tab).OrderBy(r => r.ToString()).ToList();
            sb.Append($"\n\n<color={color}>■ {name}</color>　{got.Count}/{total}");
            sb.Append(got.Count == 0 ? "\n(まだありません)" : "\n" + RoleLines(got));
        }
        if (key == null) sb.Append("\n\n<color=#ff8080>フレンドコードが取れないため、図鑑に登録できません。</color>");
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }
}
