using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using TownOfHostY.Roles.Core;
using static TownOfHostY.Translator;

namespace TownOfHostY.Modules;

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
    private static readonly Dictionary<byte, CustomRoles> pendingNew = new();
    /// <summary>試合の後に全員に知らせる「図鑑を〇個埋めた」(名前, 数)</summary>
    private static readonly List<(string name, int count)> pendingMilestones = new();
    private static bool lobbyNoticeScheduled;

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
        }
        catch (Exception ex)
        {
            Logger.Warn($"図鑑の保存に失敗: {ex.Message}", nameof(RoleCollection));
        }
    }

    /// <summary>その人の図鑑のキー(フレンドコード。無ければ PUID。どちらも無ければ登録しない)</summary>
    private static string KeyOf(PlayerControl pc)
    {
        var client = pc?.GetClient();
        var fc = client?.FriendCode;
        if (!string.IsNullOrWhiteSpace(fc)) return "FC:" + fc.Trim().Replace(':', '#').ToUpperInvariant();
        var puid = client?.ProductUserId;
        if (!string.IsNullOrWhiteSpace(puid)) return "PUID:" + puid.Trim();
        return null;
    }

    private static string PlainName(PlayerControl pc)
    {
        if (pc == null) return "";
        if (Main.AllPlayerNames != null && Main.AllPlayerNames.TryGetValue(pc.PlayerId, out var n) && !string.IsNullOrEmpty(n)) return n;
        return pc.Data?.PlayerName ?? "";
    }

    /******** 図鑑に載る役職 ********/

    private static HashSet<CustomRoles> allRoles;
    /// <summary>図鑑に載る役職(メインの役職。コンビの親(シグナル&コーリングなど)と属性は除く)</summary>
    private static HashSet<CustomRoles> AllRoles
        => allRoles ??= CustomRoleManager.AllRolesInfo
            .Where(kv => kv.Value.CustomRoleType != CustomRoleTypes.Unit && !kv.Key.IsAddOn() && !kv.Key.IsOtherAddOn()
                && kv.Key is not CustomRoles.GM and not CustomRoles.HASFox and not CustomRoles.HASTroll)
            .Select(kv => kv.Key)
            .ToHashSet();

    private static Dictionary<CustomRoles, TabGroup> unitMembers;
    /// <summary>役職の陣営(/rc の絞り込みと見出し用)。コンビの役職(シグナル・コーリングなど)はコンビ</summary>
    private static TabGroup TeamOf(CustomRoles role)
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

    private static string ColoredRole(CustomRoles role) => Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role));
    private static string CountText(int count)
        => $"<color={(count % 100 == 0 ? HundredColor : NumberColor)}>{count}</color>";

    /******** 試合の始め: 登録 ********/

    /// <summary>役職が配られた直後に呼ぶ(ホスト)</summary>
    public static void OnRolesAssigned()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        try
        {
            EnsureLoaded();
            pendingNew.Clear();
            bool changed = false;
            foreach (var pc in Main.AllPlayerControls)
            {
                if (pc == null || pc.Data == null || pc.Data.Disconnected) continue;
                var role = pc.GetCustomRole();
                if (!AllRoles.Contains(role)) continue;
                var key = KeyOf(pc);
                if (key == null) continue;
                if (!entries.TryGetValue(key, out var e)) entries[key] = e = new Entry();
                e.Name = PlainName(pc);
                if (!e.Roles.Add(role)) continue;
                changed = true;
                pendingNew[pc.PlayerId] = role;
                var count = e.Roles.Count(r => AllRoles.Contains(r));
                Logger.Info($"{e.Name} の図鑑に {role} を登録 ({count}個)", nameof(RoleCollection));
                if (count % 10 == 0) pendingMilestones.Add((e.Name, count));
            }
            if (changed) Save();
        }
        catch (Exception ex)
        {
            Logger.Warn($"図鑑の登録に失敗: {ex}", nameof(RoleCollection));
        }
    }

    /// <summary>初めて引いた役職を本人に知らせる(最初の会議の始め・ロビーに戻った後)</summary>
    public static void SendNewRoleNotices()
    {
        if (!AmongUsClient.Instance.AmHost || pendingNew.Count == 0) return;
        EnsureLoaded();
        foreach (var (id, role) in pendingNew.ToArray())
        {
            var pc = Utils.GetPlayerById(id);
            if (pc == null || pc.Data == null || pc.Data.Disconnected) continue;
            var key = KeyOf(pc);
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
        if (pendingNew.Count == 0 && pendingMilestones.Count == 0) return;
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
        }, 8f, "RoleCollection.LobbyNotice");
    }

    /******** /rc ********/

    /// <summary>/rc [陣営]: 自分が引いた役職の一覧(ロビーのみ・本人にだけ)</summary>
    public static void Show(PlayerControl player, string filterArg)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!GameStates.IsLobby)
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
            sb.Append(got.Count == 0 ? "\n(まだありません)" : "\n" + string.Join(" ・ ", got.Select(ColoredRole)));
        }
        if (key == null) sb.Append("\n\n<color=#ff8080>フレンドコードが取れないため、図鑑に登録できません。</color>");
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }
}
