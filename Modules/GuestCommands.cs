using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// ゲスト(ホスト以外)が使えるコマンドのオン/オフ (TOH_Zero)。オフのコマンドを使うと、本人にだけ「使えない」と出す
/// </summary>
public static class GuestCommands
{
    private static readonly (string key, string[] cmds)[] Defs =
    {
        ("GuestCmdRename", new[] { "/rename", "/rn" }),
        ("GuestCmdLastResult", new[] { "/l", "/lastresult" }),
        ("GuestCmdKillLog", new[] { "/kl", "/killlog" }),
        ("GuestCmdAll", new[] { "/a", "/all" }),
        ("GuestCmdNow", new[] { "/n", "/now" }),
        ("GuestCmdHelp", new[] { "/h", "/help" }),
        ("GuestCmdMyRole", new[] { "/m", "/myrole" }),
        ("GuestCmdTemplate", new[] { "/t", "/template" }),
        ("GuestCmdVoice", new[] { "/vo", "/voice" }),
        ("GuestCmdWhisper", new[] { "/c" }),
        ("GuestCmdTeamChat", new[] { "/tc", "/teamchat", "/impchat", "/lc", "/loverschat", "/jc", "/jackalchat", "/rdc", "/reindeerchat" }),
        ("GuestCmdTimer", new[] { "/timer", "/tm" }),
        ("GuestCmdReady", new[] { "/ready", "/rd" }),
        ("GuestCmdCo", new[] { "/co", "/cl", "/colist" }),
        ("GuestCmdAdd", new[] { "/add", "/追加" }),
        ("GuestCmdKillFlash", new[] { "/killflash", "/kf" }),
        ("GuestCmdVote", new[] { "/vote", "/vt" }),
        ("GuestCmdRoleCollection", new[] { "/rc", "/rolecollection", "/rolescollection" }),
        ("GuestCmdAward", new[] { "/award", "/awards", "/aw" }),
        ("GuestCmdStats", new[] { "/stats", "/stat", "/統計", "/st" }),
        ("GuestCmdTeamHope", new[] { "/hp", "/hope" }),
        ("GuestCmdGuide", new[] { "/guide", "/はじめて", "/g" }),
        ("GuestCmdTeamStats", new[] { "/teamstats", "/陣営統計", "/ts" }),
        ("GuestCmdLobbyTag", new[] { "/oni", "/鬼ごっこ" }),
        ("GuestCmdMe", new[] { "/me", "/成績" }),
        ("GuestCmdRoleBalance", new[] { "/rb", "/rolebalance", "/バランス" }),
        ("GuestCmdGhostList", new[] { "/gh", "/ghost", "/霊界" }),
    };
    private static readonly Dictionary<string, OptionItem> Options = new();

    public static void SetupCustomOption(int id)
    {
        Options.Clear();
        TextOptionItem.Create(id, "Head.GuestCommands", TabGroup.ModMainSettings)
            .SetColor(new Color32(180, 230, 160, 255))
            .SetGameMode(CustomGameMode.All);
        for (int i = 0; i < Defs.Length; i++)
        {
            var (key, cmds) = Defs[i];
            var opt = BooleanOptionItem.Create(id + 1 + i, key, true, TabGroup.ModMainSettings, false)
                .SetGameMode(CustomGameMode.All);
            foreach (var c in cmds) Options[c] = opt;
        }
    }

    /// <summary>ゲストがそのコマンドを使えるか(設定に無いコマンドは今まで通り使える)</summary>
    public static bool IsAllowed(string cmd)
        => !Options.TryGetValue(cmd.ToLowerInvariant(), out var opt) || opt.GetBool();

    /// <summary>
    /// ゲストの /rename: ロビーで自分の名前を変える。
    /// 長さは本編と同じ 10 文字まで。名前の色や大きさを変えるタグ(&lt; &gt;)は使えない
    /// </summary>
    public static void Rename(PlayerControl player, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        var title = "<color=#b4e6a0>【名前の変更】</color>";
        if (!GameStates.IsLobby)
        {
            Utils.SendMessageAutoSplit("/rename はロビーでだけ使えます。", true, title, player.PlayerId);
            return;
        }
        var name = string.Join(" ", args.Skip(1)).Trim();
        if (name == "")
        {
            Utils.SendMessageAutoSplit("使い方: /rename 新しい名前", true, title, player.PlayerId);
            return;
        }
        name = name.Replace("<", "＜").Replace(">", "＞").Replace("\n", "").Replace("\r", "");
        if (name.Length > 10) name = name.Substring(0, 10);
        var old = player.Data?.PlayerName ?? "";
        player.RpcSetName(name);
        // 最初の試合の前は名前の一覧がまだ無い(試合が始まる時に作られる)
        if (Main.AllPlayerNames != null) Main.AllPlayerNames[player.PlayerId] = name;
        ReadyCheck.Refresh(player); // 準備OK のマークを付け直す
        Logger.Info($"{old} が /rename で {name} に名前を変えた", nameof(GuestCommands));
        Utils.SendMessageAutoSplit($"名前を「{name}」に変えました。", true, title, player.PlayerId);
    }
}
