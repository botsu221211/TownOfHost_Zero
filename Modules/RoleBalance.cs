using System.Collections.Generic;
using System.Linq;
using System.Text;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// /rb: 役職ごとの勝率の一覧 (TOH_Zero)。どの役職が勝ちすぎ・負けすぎかを見て、設定の調整に使う。
/// ・数は統計 (PlayerStats) で人ごとに数えている物を、役職ごとに足した物 (同じ試合に 2 人いれば 2 回と数える)
/// ・勝ちすぎ・負けすぎは、同じ陣営の役職ぜんぶの勝率との差で決める。試合数が少ない役職は、たまたまの差が大きいので判定しない
/// </summary>
public static class RoleBalance
{
    private static readonly string Title = "<color=#7fd4ff>【役職のバランス】</color>";
    /// <summary>判定に要る試合数・陣営の平均との差 (%)</summary>
    private const int MinGames = 10;
    private const double Gap = 15;

    private static readonly (CustomRoleTypes type, TabGroup tab, string name)[] Teams =
    {
        (CustomRoleTypes.Impostor, TabGroup.ImpostorRoles, "<color=#ff1919>インポスター</color>"),
        (CustomRoleTypes.Madmate, TabGroup.MadmateRoles, "<color=#ff4500>マッドメイト</color>"),
        (CustomRoleTypes.Crewmate, TabGroup.CrewmateRoles, "<color=#8cffff>クルー</color>"),
        (CustomRoleTypes.Neutral, TabGroup.NeutralRoles, "<color=#ffa500>第三陣営</color>"),
    };

    private static double Rate(int wins, int games) => games == 0 ? 0 : wins * 100.0 / games;

    public static void Show(PlayerControl player, string filterArg)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        var filter = string.IsNullOrWhiteSpace(filterArg) ? null : Utils.ParseTeamFilter(filterArg);
        if (!string.IsNullOrWhiteSpace(filterArg) && !Teams.Any(t => t.tab == filter))
        {
            Reply(player, "陣営は I(インポスター) M(マッド) C(クルー) N(第三陣営) で指定してください。(例) /rb c");
            return;
        }
        var totals = PlayerStats.RoleTotals();
        if (totals.Count == 0) { Reply(player, "まだ記録がありません。\n(4人以上の試合を終えると数え始めます)"); return; }

        var sb = new StringBuilder();
        foreach (var (type, tab, name) in Teams)
        {
            if (filter != null && filter != tab) continue;
            var roles = totals.Where(r => r.role.GetCustomRoleTypes() == type).ToList();
            if (roles.Count == 0) continue;
            var average = Rate(roles.Sum(r => r.wins), roles.Sum(r => r.games));
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append($"■ {name}　平均 {average:0}%");

            var judged = roles.Where(r => r.games >= MinGames).ToList();
            // 陣営を指定した時は全部。指定が無ければ、気になる役職だけ
            var shown = (filter != null ? roles : judged.Where(r => System.Math.Abs(Rate(r.wins, r.games) - average) >= Gap))
                .OrderByDescending(r => r.games >= MinGames).ThenByDescending(r => Rate(r.wins, r.games)).ThenByDescending(r => r.games).ToList();
            foreach (var (role, games, wins) in shown)
            {
                var rate = Rate(wins, games);
                var mark = games < MinGames ? "<color=#888888>(まだ少ない)</color>"
                    : rate - average >= Gap ? "<color=#ff8080>▲勝ちすぎ</color>"
                    : average - rate >= Gap ? "<color=#80b0ff>▼負けすぎ</color>" : "";
                sb.Append($"\n{Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))} {rate:0}% ({games}試合{wins}勝) {mark}");
            }
            if (shown.Count == 0) sb.Append(judged.Count == 0 ? $"\nまだ {MinGames} 試合出た役職がありません" : "\n大きな差のある役職はありません");
        }
        if (sb.Length == 0) sb.Append("その陣営の記録はまだありません。");
        sb.Append(filter == null ? "\n\n/rb c のように陣営(I M C N)を付けると全部出ます" : $"\n\n▲▼は陣営の平均と {Gap:0}% 以上ちがう役職です");
        Reply(player, sb.ToString());
    }

    private static void Reply(PlayerControl to, string text) => Utils.SendMessageAutoSplit(text, true, Title, to.PlayerId);
}
