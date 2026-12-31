using System.Collections.Generic;
using System.Linq;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 同じ役職を連続して引かない (TOH_Zero)
/// ・前の試合で配られた役職を覚えておき、同じ人に同じ役職が配られないように選ぶ
/// ・ほかに配れる人がいない時は、そのまま前と同じ人に配る(役職が出なくなることはない)
/// ・普通のクルーメイト・インポスター(役職なし)は対象外
/// ・人はフレンドコードで見分ける(無い時は名前)。ホストが MOD を起動し直すと忘れる
/// </summary>
public static class NoRepeatRole
{
    public static OptionItem Option;
    public static bool Enabled => Option?.GetBool() == true;

    /// <summary>[人, 前の試合の役職]</summary>
    private static readonly Dictionary<string, CustomRoles> lastRoles = new();

    private static string Key(PlayerControl pc)
    {
        var code = pc?.Data?.FriendCode;
        return string.IsNullOrEmpty(code) ? pc?.Data?.PlayerName ?? "" : code;
    }

    public static bool HadLastTime(PlayerControl pc, CustomRoles role)
        => lastRoles.TryGetValue(Key(pc), out var last) && last == role;

    /// <summary>role を配る人を candidates から選ぶ。前の試合で role だった人はなるべく選ばない(陣営の希望 /hp も反映)</summary>
    public static PlayerControl Pick(CustomRoles role, List<PlayerControl> candidates, IRandom rand)
    {
        if (Enabled)
        {
            var others = candidates.Where(pc => !HadLastTime(pc, role)).ToList();
            if (others.Count > 0)
            {
                if (others.Count < candidates.Count)
                    Logger.Info($"{role}: 前の試合と同じ人を避けて選びます", nameof(NoRepeatRole));
                return TeamHope.WeightedPick(role, others, rand);
            }
        }
        return TeamHope.WeightedPick(role, candidates, rand);
    }

    /// <summary>この試合で配った役職を覚える(役職を配り終わった後に呼ぶ)</summary>
    public static void Record()
    {
        lastRoles.Clear();
        foreach (var pc in Main.AllPlayerControls)
        {
            var role = PlayerState.GetByPlayerId(pc.PlayerId)?.GetNowMainRole() ?? CustomRoles.NotAssigned;
            if (role == CustomRoles.NotAssigned) continue;
            lastRoles[Key(pc)] = role;
        }
    }
}
