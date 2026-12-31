using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;

using TownOfHostZero.Roles;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 確定役職 (TOH_Zero・ホストのみ)
/// ・/force 役職名 で、その役職を次の試合から必ず出すようにする。同じ役職でもう一度打つと解除
/// ・/force だけで今の確定役職の一覧、/force clear で全部解除
/// ・役職の抽選が終わった後に、入っていなければ同じ陣営の枠の役職と入れ替えて入れる(陣営の人数は変えない)
/// ・設定の出現率は変えない(解除すれば元どおり)。MOD を閉じるまで残る
/// </summary>
public static class ForcedRoles
{
    private static readonly string Title = "<color=#ffd84d>【確定役職】</color>";
    /// <summary>確定にした役職(入れた順)</summary>
    private static readonly List<CustomRoles> forced = new();

    private static void Reply(PlayerControl host, string text)
        => Utils.SendMessageAutoSplit(text, true, Title, host.PlayerId);

    private static string RoleName(CustomRoles role)
        => Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role));

    /// <summary>/force 役職名 ・ /force ・ /force clear</summary>
    public static void Command(PlayerControl host, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || host == null || !host.AmOwner) return;
        var name = string.Join(" ", args.Skip(1)).Trim();
        if (name == "")
        {
            Reply(host, forced.Count == 0
                ? "確定役職はありません。\n/force 役職名 で、その役職が毎試合必ず出るようになります(もう一度打つと解除)。"
                : $"確定役職: {string.Join(" ・ ", forced.Select(RoleName))}\n(/force 役職名 で解除 ・ /force clear で全部解除)");
            return;
        }
        if (name.ToLowerInvariant() is "clear" or "reset" or "全部解除")
        {
            forced.Clear();
            Logger.Info("確定役職を全部解除", nameof(ForcedRoles));
            Reply(host, "確定役職を全部解除しました。");
            return;
        }

        var role = ChatCommands.FindRoleByName(name);
        if (role == null || !CustomRolesHelper.AllMainRoles.Contains(role.Value)
            || role.Value.IsCCRole() || CustomRolesHelper.AllHASRoles.Contains(role.Value)) // 猫取り・かくれんぼ専用の役職は、普通の試合に入れると試合が始まらない
        {
            Reply(host, ChatCommands.RoleNotFoundText(name, false) + "\n(属性と、猫取り・かくれんぼ専用の役職は確定にできません)");
            return;
        }
        var r = role.Value;
        if (forced.Remove(r))
        {
            Logger.Info($"確定役職を解除: {r}", nameof(ForcedRoles));
            Reply(host, $"{RoleName(r)} の確定を解除しました。");
            return;
        }
        forced.Add(r);
        Logger.Info($"確定役職に追加: {r}", nameof(ForcedRoles));
        Reply(host, $"{RoleName(r)} を確定にしました。次の試合から必ず出ます。\n(もう一度 /force {Utils.GetRoleName(r)} で解除)");
    }

    private static CustomRoleTypes AssignType(CustomRoles role)
        => role.GetRoleAssignInfo()?.AssignRoleType ?? role.GetCustomRoleTypes();
    private static CustomRoles[] Unit(CustomRoles role)
        => role.GetRoleAssignInfo()?.AssignUnitRoles
           ?? (role == CustomRoles.Lovers ? new[] { role, role } : new[] { role });

    /// <summary>
    /// 役職の抽選が終わった後に呼ぶ(RoleAssignManager.SelectAssignRoles から)。
    /// 確定役職が入っていなければ、同じ陣営の枠の役職と入れ替えて入れる。陣営の枠に空きがあれば足す
    /// </summary>
    public static void Apply(List<CustomRoles> list, Dictionary<CustomRoleTypes, int> assignCount)
    {
        if (forced.Count == 0 || list == null) return;
        try
        {
            int players = GameData.Instance.PlayerCount;
            int impSlots = System.Math.Min(players, Main.RealOptionsData?.GetInt(Int32OptionNames.NumImpostors) ?? 1);
            int otherSlots = players - impSlots;
            var rand = IRandom.Instance;
            int added = 0, failed = 0;
            // 組で出る役職の片方 (シグナルとコーリングのシグナルなど)。入れ替えると相方だけ残ってしまうので、入れ替えない
            var unitMembers = new HashSet<CustomRoles>(System.Enum.GetValues(typeof(CustomRoles)).Cast<CustomRoles>()
                .Select(Unit).Where(u => u.Length > 1).SelectMany(u => u));

            foreach (var role in forced)
            {
                if (list.Contains(role)) continue;
                var unit = Unit(role);
                var removed = new List<CustomRoles>();
                bool ok = true;
                foreach (var u in unit)
                {
                    var type = AssignType(u);
                    bool isImp = type == CustomRoleTypes.Impostor;
                    int used = list.Count(x => (AssignType(x) == CustomRoleTypes.Impostor) == isImp);
                    if (used < (isImp ? impSlots : otherSlots))
                    {
                        list.Add(u); // 枠に空きがある(残りはバニラの役職になる所)
                        continue;
                    }
                    // 入れ替える相手: 同じ陣営の、確定でない・組で出ない役職。いなければ同じ枠(インポスター / それ以外)の役職
                    bool Swappable(CustomRoles x) => !forced.Contains(x) && Unit(x).Length == 1 && !unitMembers.Contains(x);
                    var pool = list.Where(x => Swappable(x) && AssignType(x) == type).ToList();
                    if (pool.Count == 0) pool = list.Where(x => Swappable(x) && (AssignType(x) == CustomRoleTypes.Impostor) == isImp).ToList();
                    if (pool.Count == 0) { ok = false; break; }
                    var victim = pool[rand.Next(pool.Count)];
                    list.Remove(victim);
                    removed.Add(victim);
                    list.Add(u);
                }
                if (ok)
                {
                    added++;
                    Logger.Info($"確定役職 {role} を入れた(入れ替え: {(removed.Count == 0 ? "なし" : string.Join(", ", removed))})", nameof(ForcedRoles));
                }
                else
                {
                    // 入れきれなかった分は元に戻す
                    foreach (var u in unit) list.Remove(u);
                    list.AddRange(removed);
                    failed++;
                    Logger.Warn($"確定役職 {role} は枠が足りず入れられなかった", nameof(ForcedRoles));
                }
            }

            foreach (var type in assignCount.Keys.ToList())
                assignCount[type] = list.Count(x => AssignType(x) == type);
            Logger.Info($"確定役職: {added} 個入れた・{failed} 個入れられなかった", nameof(ForcedRoles));
        }
        catch (System.Exception ex)
        {
            Logger.Error($"確定役職を入れられなかった: {ex}", nameof(ForcedRoles));
        }
    }
}
