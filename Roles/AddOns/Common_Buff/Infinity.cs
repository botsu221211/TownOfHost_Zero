using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Attributes;
using static TownOfHostZero.Options;

namespace TownOfHostZero.Roles.AddOns.Common;

/// <summary>
/// インフィニティ (TOH_Zero のネタ属性)「無限の命は我が手に」
/// 死ぬと次のターン (次の会議が終わった後) に生き返る。何回でも
/// ・会議が始まった時に死んでいたインフィニティを、その会議が終わってから生き返らせる (生き返らせるのは Modules.Revive)
///   追放されて死んだ時は、次の会議が終わった後に生き返る
/// ・死んでいる間も、ほかの人の役職は見えない (HidesRolesFrom)
/// ・部屋を抜けた人は生き返らない
/// </summary>
[HarmonyPatch]
public static class Infinity
{
    private static readonly int Id = (int)offsetId.AddonBuff + 1400;
    private static Color RoleColor = Utils.GetRoleColor(CustomRoles.Infinity);
    public static string SubRoleMark = Utils.ColorString(RoleColor, "∞");
    private static List<byte> playerIdList = new();

    public static void SetupCustomOption()
    {
        SetupRoleOptions(Id, TabGroup.Addons, CustomRoles.Infinity);
    }
    [GameModuleInitializer]
    public static void Init()
    {
        playerIdList = new();
    }
    public static void Add(byte playerId)
    {
        if (!playerIdList.Contains(playerId))
            playerIdList.Add(playerId);
    }

    /// <summary>
    /// 死んでいるインフィニティか。役職を知ったまま生き返ると強すぎるので、幽霊の時に見える
    /// ほかの人の役職・陣営・タスク・死因を見せない (それぞれの表示の所から呼ぶ)
    /// </summary>
    public static bool HidesRolesFrom(PlayerControl seer)
        => seer != null && !seer.IsAlive() && seer.Is(CustomRoles.Infinity);

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start)), HarmonyPostfix]
    public static void OnMeetingStart()
    {
        if (!AmongUsClient.Instance.AmHost || playerIdList.Count == 0) return;
        try
        {
            foreach (var id in playerIdList)
            {
                var state = PlayerState.GetByPlayerId(id);
                var pc = Utils.GetPlayerById(id);
                if (state == null || !state.IsDead || pc == null || pc.Data == null || pc.Data.Disconnected) continue;
                if (state.DeathReason == CustomDeathReason.Disconnected || !pc.Is(CustomRoles.Infinity)) continue;
                Logger.Info($"{pc.GetNameWithRole()} はインフィニティなので、会議の後に生き返る", nameof(Infinity));
                Modules.Revive.Reserve(id);
            }
        }
        catch (System.Exception ex) { Logger.Swallowed(ex); }
    }
}
