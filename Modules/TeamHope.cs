using System.Collections.Generic;
using System.Linq;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 陣営の希望 /hp (TOH_Zero)
/// ・ロビーで「/hp I」のように打つと、次の試合でその陣営の役職が少しだけ当たりやすくなる
///   I(インポスター) M(マッド) C(クルー) N(ニュートラル)。/hp off で取り消し、/hp だけで今の希望を見る
/// ・役職を配る人を選ぶ時、希望した陣営の役職なら選ばれやすく(×1.5)、ほかの陣営の役職なら選ばれにくく(×1/1.5)する
/// ・希望は次の 1 試合だけ。試合が始まると消える
/// ・普通のインポスター・クルーメイト(役職なし)は本編が配るので変わらない
/// </summary>
public static class TeamHope
{
    private const string Title = "<color=#ffb347>【陣営の希望】</color>";
    /// <summary>希望した陣営の役職の選ばれやすさ(ほかの陣営はこの逆数)</summary>
    private const float Boost = 1.5f;

    /// <summary>[人, 希望の陣営]</summary>
    private static readonly Dictionary<string, CustomRoleTypes> hopes = new();

    private static string Key(PlayerControl pc) => RoleCollection.KeyOf(pc) ?? ("NAME:" + (pc?.Data?.PlayerName ?? ""));

    private static readonly (CustomRoleTypes type, string name, string color, string[] words)[] Teams =
    {
        (CustomRoleTypes.Impostor, "インポスター", "#ff1919", new[] { "i", "imp", "impostor", "イ", "インポ", "インポスター" }),
        (CustomRoleTypes.Madmate, "マッド", "#ff7f50", new[] { "m", "mad", "madmate", "マ", "マッド" }),
        (CustomRoleTypes.Crewmate, "クルー", "#8cffff", new[] { "c", "crew", "crewmate", "ク", "クルー" }),
        (CustomRoleTypes.Neutral, "ニュートラル", "#ffa500", new[] { "n", "neu", "neutral", "ニ", "ニュートラル", "第三", "第三陣営" }),
    };

    private static string TeamText(CustomRoleTypes type)
    {
        var t = Teams.First(x => x.type == type);
        return $"<color={t.color}>{t.name}</color>";
    }

    /// <summary>/hp [陣営]</summary>
    public static void Command(PlayerControl player, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        var key = Key(player);
        if (args.Length < 2)
        {
            var now = hopes.TryGetValue(key, out var h) ? $"今の希望: {TeamText(h)}" : "今は希望なし";
            Utils.SendMessageAutoSplit($"{now}\n\n使い方: /hp I・M・C・N\n I(インポスター) M(マッド) C(クルー) N(ニュートラル)\n/hp off で取り消し\n\n次の試合だけ、その陣営の役職が少しだけ当たりやすくなります。", true, Title, player.PlayerId);
            return;
        }
        var word = args[1].Trim().ToLowerInvariant();
        if (word is "off" or "x" or "なし" or "取り消し")
        {
            hopes.Remove(key);
            Utils.SendMessageAutoSplit("陣営の希望を取り消しました。", true, Title, player.PlayerId);
            return;
        }
        if (!GameStates.IsLobby)
        {
            Utils.SendMessageAutoSplit("/hp はロビーでだけ使えます。", true, Title, player.PlayerId);
            return;
        }
        var team = Teams.FirstOrDefault(t => t.words.Contains(word));
        if (team.words == null)
        {
            Utils.SendMessageAutoSplit("陣営は I(インポスター) M(マッド) C(クルー) N(ニュートラル) のどれかです。", true, Title, player.PlayerId);
            return;
        }
        hopes[key] = team.type;
        Logger.Info($"{player.Data?.PlayerName} が {team.type} を希望", nameof(TeamHope));
        Utils.SendMessageAutoSplit($"{TeamText(team.type)} を希望しました。\n次の試合で、{TeamText(team.type)}の役職が少しだけ当たりやすくなります。", true, Title, player.PlayerId);
    }

    /// <summary>pc に role を配る時の重み(希望なしは 1)</summary>
    public static float Weight(PlayerControl pc, CustomRoles role)
    {
        if (hopes.Count == 0 || !hopes.TryGetValue(Key(pc), out var hope)) return 1f;
        return role.GetCustomRoleTypes() == hope ? Boost : 1f / Boost;
    }

    /// <summary>重みを付けて candidates から 1 人選ぶ</summary>
    public static PlayerControl WeightedPick(CustomRoles role, List<PlayerControl> candidates, IRandom rand)
    {
        if (hopes.Count == 0) return candidates[rand.Next(candidates.Count)];
        var weights = candidates.Select(pc => Weight(pc, role)).ToArray();
        // IRandom は整数しか出さないので 1000 倍して使う
        var total = (int)(weights.Sum() * 1000);
        var r = rand.Next(total);
        for (int i = 0; i < candidates.Count; i++)
        {
            r -= (int)(weights[i] * 1000);
            if (r < 0) return candidates[i];
        }
        return candidates[^1];
    }

    /// <summary>役職を配り終わったら消す(希望は次の 1 試合だけ)</summary>
    public static void OnRolesAssigned() => hopes.Clear();
}
