using System.Collections.Generic;
using UnityEngine;
using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Options;
using System.Linq;
using TownOfHostZero.Attributes;

namespace TownOfHostZero.Roles.AddOns.Common;

public static class Loyalty
{
    private static Color RoleColor = Utils.GetRoleColor(CustomRoles.Loyalty);
    public static string SubRoleMark = Utils.ColorString(RoleColor, "Lo");
    private static List<byte> playerIdList = new();

    [GameModuleInitializer]
    public static void Init()
    {
        playerIdList = new();
    }
    public static void Add(byte playerId)
    {
        playerIdList.Add(playerId);
        foreach (var target in Main.AllPlayerControls.Where(x => x.Is(CustomRoleTypes.Impostor)))
        {
            NameColorManager.Add(playerId, target.PlayerId);
        }
    }
    public static bool IsEnable => playerIdList.Count > 0;
    public static bool IsThisRole(byte playerId) => playerIdList.Contains(playerId);
}