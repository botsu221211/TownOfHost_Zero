using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

using TownOfHostZero.Roles;
using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Modules;

/// <summary>
/// 人数ごとのアサイン数 (TOH_Zero)
/// アサインモードが「ランダム」の時、ロビーにいる人数ごとに陣営のアサイン数(最小・最大)を決めておける。
/// ロビーの人数が変わると、その人数の設定がオンなら、陣営のアサイン数を自動でその値に変える。
/// 「変わった時に全体通知」がオンなら、変えた内容を全員に知らせる。
/// </summary>
public static class AssignByPlayerCount
{
    public const int MinPlayers = 4;
    public const int MaxPlayers = 15;

    private static OptionItem OptEnabled;
    private static OptionItem OptNotify;

    private sealed class Profile
    {
        public OptionItem Enabled;
        public readonly Dictionary<CustomRoleTypes, (OptionItem min, OptionItem max)> Values = new();
    }
    private static readonly Dictionary<int, Profile> Profiles = new();

    private static readonly CustomRoleTypes[] Types =
    {
        CustomRoleTypes.Impostor,
        CustomRoleTypes.Madmate,
        CustomRoleTypes.Crewmate,
        CustomRoleTypes.Neutral,
    };

    /// <summary>最後にアサイン数を合わせた時のロビーの人数</summary>
    private static int lastCount = -1;

    public static void SetupCustomOption(int id, OptionItem parent)
    {
        Profiles.Clear();
        OptEnabled = BooleanOptionItem.Create(id, "AssignByPlayerCount", false, TabGroup.ModMainSettings, false)
            .SetParent(parent);
        OptNotify = BooleanOptionItem.Create(id + 1, "AssignByPlayerCountNotify", true, TabGroup.ModMainSettings, false)
            .SetParent(OptEnabled);
        for (int n = MinPlayers; n <= MaxPlayers; n++)
        {
            var baseId = id + n * 10;
            var profile = new Profile();
            profile.Enabled = BooleanOptionItem.Create(baseId, "AssignForPlayers", false, TabGroup.ModMainSettings, false)
                .SetParent(OptEnabled);
            profile.Enabled.ReplacementDictionary = new() { { "%count%", n.ToString() } };
            for (int i = 0; i < Types.Length; i++)
            {
                var type = Types[i];
                var maxCount = type == CustomRoleTypes.Impostor ? 3 : 15;
                var dic = new Dictionary<string, string> { { "%roleType%", GetString($"CustomRoleTypes.{type}") } };
                var min = IntegerOptionItem.Create(baseId + 1 + i * 2, "RoleTypeMin", new(0, maxCount, 1), 0, TabGroup.ModMainSettings, false)
                    .SetParent(profile.Enabled)
                    .SetValueFormat(OptionFormat.Players);
                var max = IntegerOptionItem.Create(baseId + 2 + i * 2, "RoleTypeMax", new(0, maxCount, 1), 0, TabGroup.ModMainSettings, false)
                    .SetParent(profile.Enabled)
                    .SetValueFormat(OptionFormat.Players);
                min.ReplacementDictionary = dic;
                max.ReplacementDictionary = new(dic);
                profile.Values[type] = (min, max);
            }
            Profiles[n] = profile;
        }
    }

    private static bool Enabled => OptEnabled?.GetBool() == true && RoleAssignManager.IsRandomAssign;

    /// <summary>ロビーにいる人数</summary>
    private static int LobbyCount => PlayerControl.AllPlayerControls.ToArray().Count(p => p != null && !CustomNetObject.Is(p));

    /// <summary>ロビーで毎フレーム呼ぶ(ホスト)。人数が変わったら、その人数のアサイン数にする</summary>
    private static void Check()
    {
        if (!AmongUsClient.Instance || !AmongUsClient.Instance.AmHost || !GameStates.IsLobby || GameStates.IsInGame) return;
        if (!Enabled)
        {
            lastCount = -1;
            return;
        }
        var count = LobbyCount;
        if (count == lastCount) return;
        var first = lastCount == -1;
        lastCount = count;
        Apply(count, notify: !first);
    }

    private static void Apply(int count, bool notify)
    {
        if (!Profiles.TryGetValue(Mathf.Clamp(count, MinPlayers, MaxPlayers), out var profile) || !profile.Enabled.GetBool()) return;
        var changed = false;
        foreach (var type in Types)
        {
            var (minOpt, maxOpt) = profile.Values[type];
            var min = minOpt.GetInt();
            var max = maxOpt.GetInt();
            var before = (RoleAssignManagerMin(type), RoleAssignManager.GetTypeMax(type));
            RoleAssignManager.SetTypeMinMax(type, min, max);
            if (before.Item1 != min || before.Item2 != max) changed = true;
        }
        Logger.Info($"ロビーの人数が {count} 人になったので、陣営のアサイン数を {count} 人の設定にした(変更: {changed})", nameof(AssignByPlayerCount));
        if (!changed || !notify || OptNotify?.GetBool() != true) return;

        var lines = Types.Select(type =>
        {
            var (minOpt, maxOpt) = profile.Values[type];
            var name = Utils.ColorString(TypeColor(type), GetString($"CustomRoleTypes.{type}"));
            return $"{name}：{minOpt.GetInt()}〜{maxOpt.GetInt()}人";
        });
        Utils.SendMessageAutoSplit($"ロビーの人数が {count} 人になったので、陣営のアサイン数を変えました。\n" + string.Join("\n", lines),
            true, "<color=#7dd3fc>【アサイン数】</color>");
    }

    private static int? RoleAssignManagerMin(CustomRoleTypes type) => RoleAssignManager.GetTypeMin(type);

    private static Color TypeColor(CustomRoleTypes type) => type switch
    {
        CustomRoleTypes.Impostor => Palette.ImpostorRed,
        CustomRoleTypes.Madmate => Utils.GetRoleColor(CustomRoles.Madmate),
        CustomRoleTypes.Neutral => new Color32(255, 171, 27, 255),
        _ => Palette.CrewmateBlue,
    };

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Update))]
    private static class LobbyUpdatePatch
    {
        public static void Postfix()
        {
            try { Check(); }
            catch (System.Exception ex) { Logger.Exception(ex, nameof(AssignByPlayerCount)); }
        }
    }
}
