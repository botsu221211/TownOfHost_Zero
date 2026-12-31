// CO コマンド: TownOfHost-hamo の /co・/colist (CoLog) を参考に作成
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// CO コマンド (TOH_Zero)
/// ・/co 役職名 : 全員に「〇〇が△△をCO」と出す(1 人につき最新の CO だけ覚える)
/// ・/cl (/colist) : これまでの CO の一覧を自分だけに出す
/// </summary>
public static class CoCommand
{
    public static OptionItem Enabled;

    public static void SetupCustomOption(int id)
    {
        Enabled = BooleanOptionItem.Create(id, "CoCommand", true, TabGroup.ModMainSettings, true)
            .SetColor(new Color32(255, 105, 180, 255))
            .SetGameMode(CustomGameMode.Standard);
    }

    private static bool IsEnabled => Enabled == null || Enabled.GetBool();

    /// <summary>プレイヤー → (名前, CO した役職)</summary>
    private static readonly Dictionary<byte, (string name, CustomRoles role)> Entries = new();

    [GameModuleInitializer]
    public static void Init() => Entries.Clear();

    private static readonly string Title = "<color=#ff69b4>【CO】</color>";

    /// <summary>入力から役職を探す(日本語名・英語名どちらでも)</summary>
    private static CustomRoles? FindRole(string input)
    {
        var key = ChatCommands.RoleNameKey(input);
        if (key == "") return null;
        foreach (CustomRoles role in Enum.GetValues(typeof(CustomRoles)))
        {
            if (role >= CustomRoles.MaxMain) continue; // 属性・モード専用の役職は除く
            if (Modules.JokeRoles.IsRetired(role)) continue; // リストラした役職
            // ひらがな/カタカナ・全角/半角・空白の違いは無視する
            if (ChatCommands.RoleNameKey(role.ToString()) == key) return role;
            var name = ChatCommands.RoleNameKey(Utils.GetRoleName(role).RemoveHtmlTags());
            if (name != "" && name == key) return role;
        }
        return null;
    }

    /// <summary>/co を受け取った時に呼ぶ(ホストの画面で動く)</summary>
    public static void HandleCo(PlayerControl player, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!IsEnabled)
        {
            Utils.SendMessageAutoSplit("CO コマンドは、ホストの設定で使えなくなっています。", true, Title, player.PlayerId);
            return;
        }
        if (!GameStates.IsInGame)
        {
            Utils.SendMessageAutoSplit("CO は試合中だけ使えます。", true, Title, player.PlayerId);
            return;
        }
        if (!player.IsAlive())
        {
            Utils.SendMessageAutoSplit("死んでいると CO できません。", true, Title, player.PlayerId);
            return;
        }
        var input = string.Join(" ", args.Skip(1));
        var role = FindRole(input);
        if (role == null)
        {
            Utils.SendMessageAutoSplit(input.Trim() == "" ? "使い方: /co 役職名" : ChatCommands.RoleNotFoundText(input, false), true, Title, player.PlayerId);
            return;
        }
        var name = player.GetRealName(true);
        Entries[player.PlayerId] = (name, role.Value);
        Logger.Info($"{player.GetNameWithRole()} が {role} を CO", nameof(CoCommand));
        Utils.SendMessageAutoSplit($"{name} が {Utils.ColorString(Utils.GetRoleColor(role.Value), Utils.GetRoleName(role.Value))} を CO しました", true, Title);
    }

    /// <summary>/cl を受け取った時に呼ぶ(CO の一覧を本人だけに出す)</summary>
    public static void HandleList(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!IsEnabled)
        {
            Utils.SendMessageAutoSplit("CO コマンドは、ホストの設定で使えなくなっています。", true, Title, player.PlayerId);
            return;
        }
        if (Entries.Count == 0)
        {
            Utils.SendMessageAutoSplit("まだ誰も CO していません。", true, Title, player.PlayerId);
            return;
        }
        var sb = new StringBuilder("<color=#ffdd00>===== CO 一覧 =====</color>");
        foreach (var (id, (name, role)) in Entries)
        {
            var pc = Utils.GetPlayerById(id);
            var dead = pc != null && !pc.IsAlive() ? " <color=#888888>(死亡)</color>" : "";
            sb.Append($"\n{name} : {Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))}{dead}");
        }
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }
}
