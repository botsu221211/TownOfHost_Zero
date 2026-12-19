using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AmongUs.Data;
using AmongUs.GameOptions;
using Il2CppInterop.Runtime.InteropTypes;
using InnerNet;
using Microsoft.VisualBasic;
using TownOfHostY.Modules;
using TownOfHostY.Roles;
using TownOfHostY.Roles.AddOns.Common;
using TownOfHostY.Roles.AddOns.Crewmate;
using TownOfHostY.Roles.AddOns.Impostor;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;
using TownOfHostY.Roles.Crewmate;
using TownOfHostY.Roles.Impostor;
using TownOfHostY.Roles.Neutral;
using UnityEngine;
using static TownOfHostY.Translator;

namespace TownOfHostY;

public static class Utils
{
    public static bool IsActive(SystemTypes type)
    {
        if (ShipStatus.Instance == null) return false;
        if (ShipStatus.Instance.Systems == null) return false;

        MapNames map = MapNames.Skeld;
        try
        {
            if (Main.NormalOptions != null)
            {
                map = (MapNames)Main.NormalOptions.MapId;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"Main.NormalOptions.MapId の取得で例外: {ex.Message}", "Utils");
            map = MapNames.Skeld;
        }

        switch (type)
        {
            case SystemTypes.Electrical:
                {
                    if (map is MapNames.Fungle) return false;
                    if (!ShipStatus.Instance.Systems.ContainsKey(type)) return false;
                    var system = ShipStatus.Instance.Systems[type];
                    if (system == null) return false;
                    var SwitchSystem = system.Cast<SwitchSystem>();
                    return SwitchSystem != null && SwitchSystem.IsActive;
                }
            case SystemTypes.Reactor:
                {
                    if (map is MapNames.Polus or MapNames.Airship) return false;
                    if (!ShipStatus.Instance.Systems.ContainsKey(type)) return false;
                    var system = ShipStatus.Instance.Systems[type];
                    if (system == null) return false;
                    var ReactorSystemType = system.Cast<ReactorSystemType>();
                    return ReactorSystemType != null && ReactorSystemType.IsActive;
                }
            case SystemTypes.Laboratory:
                {
                    if (map is not MapNames.Polus) return false;
                    if (!ShipStatus.Instance.Systems.ContainsKey(type)) return false;
                    var system = ShipStatus.Instance.Systems[type];
                    if (system == null) return false;
                    var ReactorSystemType = system.Cast<ReactorSystemType>();
                    return ReactorSystemType != null && ReactorSystemType.IsActive;
                }
            case SystemTypes.LifeSupp:
                {
                    if (map is not MapNames.Skeld and not MapNames.MiraHQ) return false;
                    if (!ShipStatus.Instance.Systems.ContainsKey(type)) return false;
                    var system = ShipStatus.Instance.Systems[type];
                    if (system == null) return false;
                    var LifeSuppSystemType = system.Cast<LifeSuppSystemType>();
                    return LifeSuppSystemType != null && LifeSuppSystemType.IsActive;
                }
            case SystemTypes.Comms:
                {
                    if (!ShipStatus.Instance.Systems.ContainsKey(type)) return false;
                    var system = ShipStatus.Instance.Systems[type];
                    if (system == null) return false;

                    if (map is MapNames.MiraHQ or MapNames.Fungle)
                    {
                        var HqHudSystemType = system.Cast<HqHudSystemType>();
                        return HqHudSystemType != null && HqHudSystemType.IsActive;
                    }
                    else
                    {
                        var HudOverrideSystemType = system.Cast<HudOverrideSystemType>();
                        return HudOverrideSystemType != null && HudOverrideSystemType.IsActive;
                    }
                }
            case SystemTypes.HeliSabotage:
                {
                    if (map is not MapNames.Airship) return false;
                    if (!ShipStatus.Instance.Systems.ContainsKey(type)) return false;
                    var system = ShipStatus.Instance.Systems[type];
                    if (system == null) return false;
                    var HeliSabotageSystem = system.Cast<HeliSabotageSystem>();
                    return HeliSabotageSystem != null && HeliSabotageSystem.IsActive;
                }
            case SystemTypes.MushroomMixupSabotage:
                {
                    if (map is not MapNames.Fungle) return false;
                    if (!ShipStatus.Instance.Systems.ContainsKey(type)) return false;
                    var system = ShipStatus.Instance.Systems[type];
                    if (system == null) return false;
                    var mushroomMixupSabotageSystem = system.TryCast<MushroomMixupSabotageSystem>();
                    return mushroomMixupSabotageSystem != null && mushroomMixupSabotageSystem.IsActive;
                }
            default:
                return false;
        }
    }
    public static bool IsActiveDontOpenMeetingSabotage(out SystemTypes sabotage)
    {
        sabotage = SystemTypes.Admin;
        SystemTypes[] Sabotage = { SystemTypes.Electrical, SystemTypes.Comms,
            SystemTypes.Reactor, SystemTypes.Laboratory,
            SystemTypes.LifeSupp,  SystemTypes.HeliSabotage };

        foreach (SystemTypes type in Sabotage)
        {
            if (IsActive(type))
            {
                sabotage = type;
                return true;
            }
        }

        return false;
    }
    public static SystemTypes GetCriticalSabotageSystemType() => (Main.NormalOptions == null) ? SystemTypes.Reactor : (MapNames)Main.NormalOptions.MapId switch
    {
        MapNames.Polus => SystemTypes.Laboratory,
        MapNames.Airship => SystemTypes.HeliSabotage,
        _ => SystemTypes.Reactor,
    };
    public static void SetVision(this IGameOptions opt, bool HasImpVision)
    {
        if (HasImpVision)
        {
            opt.SetFloat(
                FloatOptionNames.CrewLightMod,
                opt.GetFloat(FloatOptionNames.ImpostorLightMod));
            if (IsActive(SystemTypes.Electrical))
            {
                opt.SetFloat(
                FloatOptionNames.CrewLightMod,
                opt.GetFloat(FloatOptionNames.CrewLightMod) * 5);
            }
            return;
        }
        else
        {
            opt.SetFloat(
                FloatOptionNames.ImpostorLightMod,
                opt.GetFloat(FloatOptionNames.CrewLightMod));
            if (IsActive(SystemTypes.Electrical))
            {
                opt.SetFloat(
                FloatOptionNames.ImpostorLightMod,
                opt.GetFloat(FloatOptionNames.ImpostorLightMod) / 5);
            }
            return;
        }
    }
    //誰かが死亡したときのメソッド
    public static void TargetDies(MurderInfo info)
    {
        PlayerControl killer = info.AppearanceKiller, target = info.AttemptTarget;

        if (!target.Data.IsDead || GameStates.IsMeeting) return;
        foreach (var seer in Main.AllPlayerControls)
        {
            if (KillFlashCheck(info, seer))
            {
                seer.KillFlash();
            }
        }
    }
    public static bool KillFlashCheck(MurderInfo info, PlayerControl seer)
    {
        PlayerControl killer = info.AppearanceKiller, target = info.AttemptTarget;
        // 霊界キルフラッシュ
        if (seer.Is(CustomRoles.GM)) return Modules.GMSettings.CanSeeKillFlash.GetBool();
        if (CheckKillFlashAfterDead(seer) && seer != target) return true;
        // ターゲット(属性)
        foreach (var subRole in PlayerState.GetByPlayerId(target.PlayerId).SubRoles)
        {
        }
        // ターゲット(役職)
        if (target == BestieWolf.EnableKillFlash) return true;

        if (seer.Data.IsDead || killer == seer || target == seer) return false;

        if (seer.GetRoleClass() is IKillFlashSeeable killFlashSeeable)
        {
            return killFlashSeeable.CheckKillFlash(info);
        }
        foreach (var subRole in PlayerState.GetByPlayerId(seer.PlayerId).SubRoles)
        {
            if (subRole == CustomRoles.AddSeer) return true;
        }

        return seer.GetCustomRole() switch
        {
            // IKillFlashSeeable未適用役職はここに書く
            _ => seer.Is(CustomRoles.SKMadmate) && Options.MadmateCanSeeKillFlash.GetBool(),
        };
    }
    public static void KillFlash(this PlayerControl player)
    {
        // サボタージュ中 (停電なども) にリアクターを光らせると、サボを重ねた扱いで Hacking 切断される (TOH_Zero)
        bool ReactorCheck = IsActiveDontOpenMeetingSabotage(out _);

        var Duration = Options.KillFlashDuration.GetFloat();
        if (ReactorCheck) Duration += 0.2f;
        //キルフラッシュ(ブラックアウト+リアクターフラッシュ)の処理
        var state = PlayerState.GetByPlayerId(player.PlayerId);
        if (player.PlayerId == 0)
        {
            FlashColor(new(1f, 0f, 0f, 0.5f));
            if (Constants.ShouldPlaySfx()) RPC.PlaySound(player.PlayerId, Sounds.KillSound);
        }
        else if (!ReactorCheck) player.ReactorFlash(0f);//リアクターフラッシュ
        // TOH_Zero: 続けて起きても、暗くするのと戻すのは 1 回ずつ (KillFlashGuard)
        Modules.KillFlashGuard.Blackout(player, Options.KillFlashDuration.GetFloat(),
            () => { state.IsBlackOut = true; player.MarkDirtySettings(); },//ブラックアウト
            () => { state.IsBlackOut = false; player.MarkDirtySettings(); });//ブラックアウト解除
    }
    public static void BlackOut(this IGameOptions opt, bool IsBlackOut)
    {
        opt.SetFloat(FloatOptionNames.ImpostorLightMod, Main.DefaultImpostorVision);
        opt.SetFloat(FloatOptionNames.CrewLightMod, Main.DefaultCrewmateVision);
        if (IsBlackOut)
        {
            opt.SetFloat(FloatOptionNames.ImpostorLightMod, 0);
            opt.SetFloat(FloatOptionNames.CrewLightMod, 0);
        }
        return;
    }
    /// <summary>
    /// seerが自分であるときのseenのRoleName + ProgressText
    /// </summary>
    /// <param name="seer">見る側</param>
    /// <param name="seen">見られる側</param>
    /// <returns>RoleName + ProgressTextを表示するか、構築する色とテキスト(bool, Color, string)</returns>
    public static (bool enabled, string text) GetRoleNameAndProgressTextData(bool isMeeting, PlayerControl seer, PlayerControl seen = null)
    {
        seen ??= seer;// CO可否表示
        var coDisplay = (seer == seen && isMeeting) ? DisplayComingOut.GetString(seer.GetCustomRole()) : "";
        var teamMark = RoleText.GetDisplayTeamMark(seer, seen);
        var roleName = RoleText.GetDisplayRoleName(isMeeting, seer, seen);
        var progressText = GetProgressText(seer, seen);
        var text = coDisplay + teamMark + roleName + (roleName != "" ? " " : "") + progressText;
        return (text != "", text);
    }
    public static string GetRoleName(CustomRoles role)
    {
        return GetRoleString(Enum.GetName(typeof(CustomRoles), role));
    }
    public static string GetAddonAbilityInfo(CustomRoles role)
    {
        var text = role.ToString();
        return GetString($"{text}Info1");
    }
    public static string GetDeathReason(CustomDeathReason status)
    {
        return GetString("DeathReason." + Enum.GetName(typeof(CustomDeathReason), status));
    }
    public static Color GetRoleColor(CustomRoles role)
    {
        if (!Main.roleColors.TryGetValue(role, out var hexColor))
        {
            hexColor = role.GetRoleInfo()?.RoleColorCode;
        }
        _ = ColorUtility.TryParseHtmlString(hexColor, out Color c);
        return c;
    }
    public static string GetRoleColorCode(CustomRoles role)
    {
        if (!Main.roleColors.TryGetValue(role, out var hexColor))
        {
            hexColor = role.GetRoleInfo()?.RoleColorCode;
        }
        return hexColor;
    }
    public static string GetVitalText(byte playerId, bool RealKillerColor = false)
    {
        var state = PlayerState.GetByPlayerId(playerId);
        string deathReason = state.IsDead ? GetString("DeathReason." + state.DeathReason) : GetString("Alive");
        if (RealKillerColor)
        {
            var KillerId = state.GetRealKiller();
            Color color = KillerId != byte.MaxValue ? Main.PlayerColors[KillerId] : GetRoleColor(CustomRoles.Doctor);
            deathReason = ColorString(color, deathReason);
        }
        return deathReason;
    }
    /// <summary>
    /// 名前の横に出す死因「(キル)」など (TOH_Zero)。
    /// 見る人が死んでいる時・GM の時は、キルした人の体の色で色を付ける(誰がキルしたか分かる)。
    /// 生きている人(ドクターなど)には今まで通りの色(キルした人が分かると強すぎるため)
    /// </summary>
    public static string DeathReasonText(byte targetId, PlayerControl seer)
    {
        var byKiller = seer != null && (!seer.IsAlive() || Modules.GMSettings.IsGM(seer));
        return byKiller
            ? $"({GetVitalText(targetId, true)})"
            : $"({ColorString(GetRoleColor(CustomRoles.Doctor), GetVitalText(targetId))})";
    }
    public static (string, Color) GetRoleTextHideAndSeek(RoleTypes oRole, CustomRoles hRole)
    {
        string text = "Invalid";
        Color color = Color.red;
        switch (oRole)
        {
            case RoleTypes.Impostor:
            case RoleTypes.Shapeshifter:
            case RoleTypes.Phantom:
                text = "Impostor";
                color = Palette.ImpostorRed;
                break;
            default:
                switch (hRole)
                {
                    case CustomRoles.Crewmate:
                        text = "Crewmate";
                        color = Color.white;
                        break;
                    case CustomRoles.HASFox:
                        text = "Fox";
                        color = Color.magenta;
                        break;
                    case CustomRoles.HASTroll:
                        text = "Troll";
                        color = Color.green;
                        break;
                }
                break;
        }
        return (text, color);
    }

    public static bool HasTasks(NetworkedPlayerInfo p, bool ForRecompute = true)
    {
        if (GameStates.IsLobby) return false;
        //Tasksがnullの場合があるのでその場合タスク無しとする
        if (p.Tasks == null) return false;
        if (p.Role == null) return false;
        if (p.Disconnected) return false;

        var hasTasks = true;
        var States = PlayerState.GetByPlayerId(p.PlayerId);
        if (p.Role.IsImpostor)
            hasTasks = false;
        //タスクはCustomRoleを元に判定する
        if (Options.CurrentGameMode == CustomGameMode.HideAndSeek)
        {
            if (p.IsDead) hasTasks = false;
            if (States.GetNowMainRole() is CustomRoles.HASFox or CustomRoles.HASTroll) hasTasks = false;
        }
        else if (Options.IsCCMode)
        {
            if (States.GetNowMainRole().IsCCLeaderRoles()) hasTasks = false;
        }
        else
        {
            // 死んでいて，死人のタスク免除が有効なら確定でfalse
            if (p.IsDead && Options.GhostIgnoreTasks.GetBool() && !p.Object.Is(CustomRoles.Gang))
            {
                return false;
            }
            // 死んでいて，妖狐がいるかつ無効化設定ならfalse
            if (CustomRoles.FoxSpirit.IsPresent() && FoxSpirit.IgnoreGhostTask && p.IsDead && !p.Object.Is(CustomRoles.Gang))
            {
                return false;
            }
            var role = States.GetNowMainRole();
            var roleClass = CustomRoleManager.GetByPlayerId(p.PlayerId);
            if (roleClass != null)
            {
                switch (roleClass.HasTasks)
                {
                    case HasTask.True:
                        hasTasks = true;
                        break;
                    case HasTask.False:
                        hasTasks = false;
                        break;
                    case HasTask.ForRecompute:
                        hasTasks = !ForRecompute;
                        break;
                }
            }
            switch (role)
            {
                case CustomRoles.GM:
                case CustomRoles.SKMadmate:
                    hasTasks = false;
                    break;
                default:
                    if (role.IsImpostor()) hasTasks = false;
                    break;
            }
            //タスクを勝利用にカウントしない
            foreach (var subRole in States.SubRoles)
                switch (subRole)
                {
                    case CustomRoles.Lovers:
                    case CustomRoles.Archenemy:
                    case CustomRoles.ChainShifterAddon:
                        hasTasks &= !ForRecompute;
                        break;
                }
            // トナカイ側になった人(プレゼントしたサンタ)のタスクは、クルーのタスク勝利に数えない(タスクはできる)
            if (States.CountType == CountTypes.Reindeer)
                hasTasks &= !ForRecompute;
        }
        return hasTasks;
    }
    private static string GetProgressText(PlayerControl seer, PlayerControl seen = null)
    {
        seen ??= seer;
        var comms = IsActive(SystemTypes.Comms);
        //seer側による変更
        bool enabled = seer == seen
                    || (Modules.GMSettings.IsGM(seer)
                        ? Modules.GMSettings.CanSeeTaskProgress.GetBool()
                        : Main.VisibleTasksCount && !seer.IsAlive() && !Options.GhostCantSeeOtherTasks.GetBool())
                    || (seen.Is(CustomRoles.GingerMan) && seer != null && !seer.IsAlive())
                    || (seen.Is(CustomRoles.Workaholic) && Workaholic.Seen && Workaholic.TaskSeen);
        string text = GetProgressText(seen.PlayerId, comms);

        seer.GetRoleClass()?.OverrideProgressTextAsSeer(seen, ref enabled, ref text);
        if (Options.IsCCMode && seer == seen)
        {
            text += CatchCat.Common.GetMark(seer);
        }

        return enabled ? text : "";
    }
    private static string GetProgressText(byte playerId, bool comms = false)
    {
        var ProgressText = new StringBuilder();
        var State = PlayerState.GetByPlayerId(playerId);
        var role = State.GetNowMainRole();
        var roleClass = CustomRoleManager.GetByPlayerId(playerId);
        ProgressText.Append(GetTaskProgressText(playerId, comms));
        ProgressText.Append(VentEnterTask.GetProgressText(playerId, comms));
        if (roleClass != null)
        {
            ProgressText.Append(roleClass.GetProgressText(comms));
        }

        if (GetPlayerById(playerId).CanMakeMadmate()) ProgressText.Append(ColorString(Palette.ImpostorRed.ShadeColor(0.5f), $"[{Options.CanMakeMadmateCount.GetInt() - Main.SKMadmateNowCount}]"));

        return ProgressText.ToString();
    }
    public static string GetTaskProgressText(byte playerId, bool comms = false)
    {
        var state = PlayerState.GetByPlayerId(playerId);
        if (state == null || state.taskState == null || !state.taskState.hasTasks)
        {
            return "";
        }

        Color TextColor = Color.yellow;
        var info = GetPlayerInfoById(playerId);
        var TaskCompleteColor = HasTasks(info) ? Color.green : GetRoleColor(state.GetNowMainRole()).ShadeColor(0.5f);
        //タスク完了後の色
        var NonCompleteColor = HasTasks(info) ? Color.yellow : Color.white;
        //カウントされない人外は白色
        if (Workhorse.IsThisRole(playerId))
            NonCompleteColor = Workhorse.RoleColor;

        var NormalColor = state.taskState.IsTaskFinished ? TaskCompleteColor : NonCompleteColor;

        TextColor = comms ? Color.gray : NormalColor;
        string Completed = comms ? "?" : $"{state.taskState.CompletedTasksCount}";
        return ColorString(TextColor, $"({Completed}/{state.taskState.AllTasksCount})");

    }
    public static (int, int) GetTasksState()
    {
        var completed = 0;
        var all = 0;
        foreach (var pc in Main.AllPlayerControls)
        {
            var taskState = PlayerState.GetByPlayerId(pc.PlayerId).taskState;
            if (taskState.hasTasks && HasTasks(pc.Data))
            {
                completed += taskState.CompletedTasksCount;
                all += taskState.AllTasksCount;
            }
        }
        (int vtComp, int vtTotal) = VentEnterTask.TaskWinCountData();
        return (completed + vtComp, all + vtTotal);
    }

    public static void ShowMyRoleInfo(PlayerControl player, byte PlayerId = byte.MaxValue)
    {
        if (!GameStates.IsInGame) return;
        string formatTag = "<size=70%><line-height=1.6pic>";

        var sb = new StringBuilder();
        // 覚醒前の覚醒役職は、自分ではクルーメイト(?)だと思っている
        var unaware = Roles.Core.Interfaces.AwakeningRole.IsUnaware(player);
        var myRole = Roles.Core.Interfaces.AwakeningRole.ShownRole(player);
        var roleInfoLong = player.GetRoleInfo(true);
        var roleName = myRole.ToString();
        if (myRole == CustomRoles.Bakery && Bakery.IsNeutral(player))
        {
            roleName = "NBakery";
        }
        if (unaware) roleName = Roles.Core.Interfaces.AwakeningRole.UnawareNameKey;

        string RoleInfoTitleString = $"{GetString("RoleInfoTitle")}";
        string RoleInfoTitle = $"{ColorString(GetRoleColor(myRole), RoleInfoTitleString)}";

        // /h r と同じ見せ方(役職名・イントロ・陣営/判定/元の役職・説明)
        formatTag = AppendRoleHeader(sb, myRole, roleName, roleInfoLong);

        SendMessageAutoSplitAndClearSB(PlayerId, sb, RoleInfoTitle, formatTag);

        if (!unaware && !myRole.IsDontShowOptionRole() && myRole != CustomRoles.GM)
        {
            formatTag = "<size=65%><line-height=1.5pic>";
            ShowChildrenSettings(Options.CustomRoleSpawnChances[myRole], ref sb);
            if (sb.Length > 0)
            {
                sb.Insert(0, formatTag);
                SendMessageAutoSplitAndClearSB(PlayerId, sb, "", formatTag);
            }
        }

        formatTag = "<size=70%><line-height=1.6pic>";
        foreach (var subRole in player.GetCustomSubRoles())
        {
            if (subRole != CustomRoles.NotAssigned)
            {
                if (myRole == CustomRoles.ChainShifter && subRole == CustomRoles.ChainShifterAddon) continue;

                var subroleName = subRole.ToString();
                if (subRole == CustomRoles.ChainShifterAddon)
                {
                    subroleName = CustomRoles.ChainShifter.ToString();
                }

                var subroleString = $"<size=85%>{GetString(subroleName)}</size>".Color(GetRoleColor(subRole).ToReadableColor());
                var subroleInfoString = $"{Modules.SwitchSafeText.Wrap(GetString($"{subroleName}InfoLong"))}</line-height></size>";

                sb.Append(subroleString).Append(formatTag).Append(subroleInfoString);

                SendMessageAutoSplitAndClearSB(PlayerId, sb, "", formatTag);
            }
        }
    }

    /// <summary>
    /// 役職の説明の頭を TownOfHost-Pko と同じ見せ方で書く(役職名を大きく・イントロ・陣営/判定/元の役職・説明)。
    /// /h r と最初の会議の役職説明で同じものを使う。続けて使う書式タグを返す
    /// </summary>
    private static string AppendRoleHeader(StringBuilder sb, CustomRoles role, string roleNameKey, string infoLong)
    {
        var roleInfo = role.GetRoleInfo();
        var color = GetRoleColor(role).ToReadableColor();
        if (roleInfo == null && role.IsAddOn())
        {
            const string addonTag = "<size=60%><line-height=1.5pic>";
            sb.Append($"<b><size=140%>{GetString(roleNameKey)}</size></b>".Color(color)).Append('\n');
            if (Translator.HasString($"{role}Info"))
                sb.Append($"<size=85%>{Modules.SwitchSafeText.Wrap(GetString($"{role}Info"))}</size>".Color(color)).Append('\n');
            sb.Append("<size=62%>").Append(Modules.SwitchSafeText.Wrap("陣営: 属性    判定: なし    元の役職: なし")).Append("</size>\n");
            sb.Append(addonTag).Append(Modules.SwitchSafeText.Wrap(StripTeamLine(infoLong))).Append("</line-height></size>");
            return addonTag;
        }
        if (roleInfo == null)
        {
            const string oldTag = "<size=70%><line-height=1.6pic>";
            sb.Append($"<size=85%>{GetString(roleNameKey)}</size>".Color(color)).Append(oldTag).Append(Modules.SwitchSafeText.Wrap(infoLong)).Append("</line-height></size>");
            return oldTag;
        }
        const string formatTag = "<size=60%><line-height=1.5pic>";
        sb.Append($"<b><size=140%>{GetString(roleNameKey)}</size></b>".Color(color)).Append('\n');
        if (Translator.HasString($"{role}Info"))
            sb.Append($"<size=85%>{Modules.SwitchSafeText.Wrap(GetString($"{role}Info"))}</size>".Color(color)).Append('\n');
        // Switch で伏字にならないように、1 行 24 文字・数字 5 つまでで折り返す (Modules/SwitchSafeText.cs)
        sb.Append("<size=62%>")
          .Append(Modules.SwitchSafeText.Wrap($"陣営: {TeamText(roleInfo.CustomRoleType)}    判定: {CountText(roleInfo.CountType)}    元の役職: {BaseRoleText(roleInfo.BaseRoleType.Invoke())}"))
          .Append("</size>\n");
        sb.Append(formatTag).Append(Modules.SwitchSafeText.Wrap(StripTeamLine(infoLong))).Append("</line-height></size>");
        return formatTag;
    }

    private static string TeamText(CustomRoleTypes type) => type switch
    {
        CustomRoleTypes.Impostor => "インポスター".Color(Palette.ImpostorRed),
        CustomRoleTypes.Madmate => "インポスター(マッドメイト)".Color(Palette.ImpostorRed),
        CustomRoleTypes.Crewmate => "クルー".Color(Palette.CrewmateBlue),
        CustomRoleTypes.Neutral => "ニュートラル".Color(new Color32(170, 170, 170, 255)),
        _ => type.ToString(),
    };
    private static string CountText(CountTypes type) => type switch
    {
        CountTypes.Impostor => "インポスター".Color(Palette.ImpostorRed),
        CountTypes.Crew => "クルー".Color(Palette.CrewmateBlue),
        CountTypes.None => "なし",
        CountTypes.OutOfGame => "なし",
        CountTypes.Jackal => GetRoleName(CustomRoles.Jackal).Color(GetRoleColor(CustomRoles.Jackal)),
        CountTypes.Pirate => GetRoleName(CustomRoles.Pirate).Color(GetRoleColor(CustomRoles.Pirate)),
        CountTypes.NineTailedFox => GetRoleName(CustomRoles.NineTailedFox).Color(GetRoleColor(CustomRoles.NineTailedFox)),
        CountTypes.Reindeer => GetRoleName(CustomRoles.Reindeer).Color(GetRoleColor(CustomRoles.Reindeer)),
        CountTypes.Zeus => GetRoleName(CustomRoles.Zeus).Color(GetRoleColor(CustomRoles.Zeus)),
        CountTypes.Demiage => GetRoleName(CustomRoles.Demiage).Color(GetRoleColor(CustomRoles.Demiage)),
        _ => type.ToString(),
    };
    private static string BaseRoleText(RoleTypes type) => type switch
    {
        RoleTypes.Crewmate => "クルーメイト",
        RoleTypes.Impostor => "インポスター",
        RoleTypes.Shapeshifter => "シェイプシフター",
        RoleTypes.Phantom => "ファントム",
        RoleTypes.Engineer => "エンジニア",
        RoleTypes.Scientist => "科学者",
        RoleTypes.Tracker => "トラッカー",
        RoleTypes.Noisemaker => "ノイズメーカー",
        RoleTypes.GuardianAngel => "守護天使",
        RoleTypes.Viper => "ヴァイパー",
        RoleTypes.Detective => "探偵",
        _ => type.ToString(),
    };
    /// <summary>説明文の最初の「[クルー陣営]」「(ニュートラル):」の行は、上に陣営を出すので消す</summary>
    private static string StripTeamLine(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var nl = text.IndexOf('\n');
        var first = (nl >= 0 ? text[..nl] : text).Trim();
        if (first.Length > 0 && first.Length <= 20 && (first[0] is '[' or '(' or '（' or '【')
            && (first.EndsWith("]") || first.EndsWith(")") || first.EndsWith("):") || first.EndsWith("]:") || first.EndsWith("】") || first.EndsWith("）")))
            return nl >= 0 ? text[(nl + 1)..] : "";
        // 「[インポスター陣営]:\n」のように同じ行に続かない形だけ消す。説明が同じ行に続く時はそのまま
        return text;
    }

    private static string GetRoleInfoLongText(CustomRoles role)
    {
        var r = role.VanillaRoleConversion();
        string roleInfoLong = "";
        if (Translator.HasString($"{role}InfoLong"))
        {
            roleInfoLong = GetString($"{role}InfoLong");
        }
        else if (Translator.HasString($"{r}InfoLong"))
        {
            roleInfoLong = GetString($"{r}InfoLong");
        }
        else if (r.IsVanilla())
        {
            var tag = "BlurbLong";
            if (r is CustomRoles.Impostor or CustomRoles.Crewmate or CustomRoles.Viper)
            {
                tag = "Blurb";
            }
            roleInfoLong = "\n" + GetString($"{r}{tag}");
        }
        else
        {
            roleInfoLong = GetString($"{role.ToString()}InfoLong");
        }

        return roleInfoLong;
    }

    public static string GetRoleInfoLongWithColor(CustomRoles role)
    {
        string roleInfoLong = GetRoleInfoLongText(role);

        return $"{GetString(role.ToString()).Color(GetRoleColor(role).ToReadableColor())}\n{roleInfoLong}";
    }

    public static void ShowRoleInfoLong(CustomRoles role, byte PlayerId = byte.MaxValue)
    {
        var sb = new StringBuilder();
        var r = role.VanillaRoleConversion();
        string roleInfoLong = GetRoleInfoLongText(r);

        string formatTag = "<size=70%><line-height=1.6pic>";

        formatTag = AppendRoleHeader(sb, role, role.ToString(), roleInfoLong);

        SendMessageAutoSplitAndClearSB(PlayerId, sb, "", formatTag);

        if (!role.IsDontShowOptionRole() && role != CustomRoles.GM)
        {
            formatTag = "<size=65%><line-height=1.5pic>";
            // 設定が無い役職(かくれんぼの役職など)もある
            if (!Options.CustomRoleSpawnChances.TryGetValue(role, out var roleOption)) return;
            ShowChildrenSettings(roleOption, ref sb);
            if (sb.Length > 0)
            {
                sb.Insert(0, formatTag);
                SendMessageAutoSplitAndClearSB(PlayerId, sb, "", formatTag);
            }
        }
    }

    // Help Now
    /// <summary>
    /// コマンドの陣営指定(I/M/C/N/U/A)。/n i ・ /n r c ・ /a r i ・ /h n m のように使う。指定がなければ null
    /// </summary>
    public static TabGroup? ParseTeamFilter(string arg) => arg?.Trim().ToLower() switch
    {
        "i" or "imp" or "impostor" or "インポスター" or "いんぽすたー" => TabGroup.ImpostorRoles,
        "m" or "mad" or "madmate" or "マッド" or "マッドメイト" or "まっど" => TabGroup.MadmateRoles,
        "c" or "crew" or "crewmate" or "クルー" or "クルーメイト" or "くるー" => TabGroup.CrewmateRoles,
        "n" or "neutral" or "ニュートラル" or "第三" or "第三陣営" => TabGroup.NeutralRoles,
        "u" or "unit" or "コンビ" or "コンビネーション" => TabGroup.UnitRoles,
        "a" or "addon" or "addons" or "属性" => TabGroup.Addons,
        _ => null,
    };
    /// <summary>役職が陣営指定に合うか(指定なしなら常に true)</summary>
    public static bool MatchesTeam(CustomRoles role, TabGroup? filter)
        => filter == null || (Options.CustomRoleSpawnChances.TryGetValue(role, out var option) && option.Tab == filter);

    public static void ShowActiveSettingsHelp(byte PlayerId = byte.MaxValue, TabGroup? filter = null)
    {
        string formatTag = "<size=65%><line-height=1.5pic>";

        if (Options.CurrentGameMode == CustomGameMode.HideAndSeek)
        {
            SendMessageAutoSplit(GetString("CurrentActiveSettingsHelp") + ":", true, sendTo: PlayerId);
            SendMessageAutoSplit(GetString("HideAndSeekInfo"), true, sendTo: PlayerId);
            if (CustomRoles.HASFox.IsEnable()) { SendMessageAutoSplit(GetRoleName(CustomRoles.HASFox) + GetString("HASFoxInfoLong"), true, sendTo: PlayerId); }
            if (CustomRoles.HASTroll.IsEnable()) { SendMessageAutoSplit(GetRoleName(CustomRoles.HASTroll) + GetString("HASTrollInfoLong"), true, sendTo: PlayerId); }
        }
        else if (Options.IsCCMode)
        {
            CatchCat.Infomation.ShowSettingHelp(PlayerId);
        }
        else
        {
            //if (Options.IsONMode)
            //{
            //    SendMessage(GetString("ONInfoStart") + ":", PlayerId);
            //    SendMessage(GetString("ONInfo1"), PlayerId);
            //    SendMessage(GetString("ONInfo2"), PlayerId);
            //    SendMessage(GetString("ONInfo3"), PlayerId);
            //}
            //else

            //if (Options.DisableDevices.GetBool()) { SendMessage(GetString("DisableDevicesInfo"), PlayerId); }
            //if (Options.SyncButtonMode.GetBool()) { SendMessage(GetString("SyncButtonModeInfo"), PlayerId); }
            //if (Options.SabotageTimeControl.GetBool()) { SendMessage(GetString("SabotageTimeControlInfo"), PlayerId); }

            formatTag = "<size=70%><line-height=1.6pic>";
            if (filter == null && Options.RandomMapsMode.GetBool())
            {
                SendMessageAutoSplit($"{formatTag}{GetString("RandomMapsModeInfo")}", false, "", PlayerId, formatTag);
            }
            if (filter == null && Options.IsStandardHAS)
            {
                SendMessageAutoSplit($"{formatTag}{GetString("StandardHASInfo")}", false, "", PlayerId, formatTag);
            }
            if (filter == null && Options.EnableGM.GetBool())
            {
                SendMessageAutoSplit($"{formatTag}{GetRoleName(CustomRoles.GM)}{GetString("GMInfoLong")}", false, "", PlayerId, formatTag);
            }

            foreach (var role in CustomRolesHelper.AllStandardRoles)// OneNight追加時にワンナイト役職も含める
            {
                //if (Options.IsONMode && !role.IsONRole()) continue;
                if (!role.IsEnable() || role.IsVanilla()) continue;
                if (role is CustomRoles.NormalImpostor) continue;
                if (!MatchesTeam(role, filter)) continue;

                string infoLongText = "";
                var roleName = Enum.GetName(typeof(CustomRoles), role);
                var vanillaName = Enum.GetName(typeof(CustomRoles), role.VanillaRoleConversion());
                if (Translator.HasString(roleName + "InfoLong"))
                {
                    infoLongText = GetString(roleName + "InfoLong");
                }
                else if (Translator.HasString(vanillaName + "InfoLong"))
                {
                    infoLongText = GetString(vanillaName + "InfoLong");
                }
                else if (role.IsNormalVanillaRole())
                {
                    infoLongText = '\n' + GetString(vanillaName + "BlurbLong");
                }
                else
                {
                    infoLongText = GetString(roleName + "InfoLong");
                }

                var sb = new StringBuilder();
                formatTag = "<size=70%><line-height=1.6pic>";

                sb.Append($"<size=85%>{GetRoleName(role)}</size>".Color(GetRoleColor(role).ToReadableColor()))
                    .Append(formatTag).Append('\n').Append(infoLongText);
                SendMessageAutoSplitAndClearSB(PlayerId, sb, "", formatTag);

                //setting
                formatTag = "<size=60%><line-height=1.5pic>";
                ShowChildrenSettings(Options.CustomRoleSpawnChances[role], ref sb);
                if (sb.Length > 0)
                {
                    sb.Insert(0, formatTag);
                    SendMessageAutoSplit(sb.ToString(), false, "", PlayerId, formatTag);
                }
            }

            foreach (var role in CustomRolesHelper.AllAddOnRoles.Where(role => role.IsOtherAddOn()))
            {
                if (!role.IsEnable() || !MatchesTeam(role, filter)) continue;
                var addonName = role.ToString();
                var sb = new StringBuilder();
                formatTag = "<size=70%><line-height=1.6pic>";

                sb.Append($"<size=85%>{GetRoleName(role)}</size>".Color(GetRoleColor(role).ToReadableColor()))
                    .Append(formatTag).Append(GetString($"{addonName}InfoLong"));
                SendMessageAutoSplitAndClearSB(PlayerId, sb, "", formatTag);

                //setting
                formatTag = "<size=60%><line-height=1.5pic>";
                ShowChildrenSettings(Options.CustomRoleSpawnChances[role], ref sb);
                if (sb.Length > 0)
                {
                    sb.Insert(0, formatTag);
                    SendMessageAutoSplit(sb.ToString(), false, "", PlayerId, formatTag);
                }
            }

            foreach (var role in CustomRolesHelper.AllAddOnRoles.Where(role => role.IsAddOn()))
            {
                if (!role.IsEnable() || !MatchesTeam(role, filter)) continue;
                var addonName = role.ToString();
                var sb = new StringBuilder();
                formatTag = "<size=70%><line-height=1.6pic>";

                sb.Append($"<size=85%>{GetRoleName(role)}</size>".Color(GetRoleColor(role).ToReadableColor()))
                    .Append(formatTag).Append(GetString($"{addonName}InfoLong"));

                SendMessageAutoSplit(sb.ToString(), false, "", PlayerId, formatTag);
            }
        }
        if (filter == null && Options.NoGameEnd.GetBool())
        {
            formatTag = "<size=70%><line-height=1.6pic>";
            SendMessageAutoSplit($"{formatTag}{GetString("NoGameEndInfo")}", false, "", PlayerId, formatTag);
        }
    }
    // Now
    public static void ShowActiveSettings(byte PlayerId = byte.MaxValue, TabGroup? filter = null)
    {
        bool roleAssignRandomMode = RoleAssignManager.OptionAssignMode.GetBool();
        string formatTag = $"<size={ActiveSettingsSize}>";

        var title = $"【{GetString("Settings")}】".Color(Color.yellow);
        var mapId = Main.NormalOptions.MapId;
        if (Options.HideGameSettings.GetBool() && PlayerId != byte.MaxValue)
        {
            SendMessageAutoSplit(GetString("Message.HideGameSettings"), true, title, PlayerId);
            return;
        }
        var sb = new StringBuilder();
        if (Options.CurrentGameMode == CustomGameMode.HideAndSeek)
        {
            sb.Append(GetString("Roles")).Append(':');
            if (CustomRoles.HASFox.IsEnable()) sb.AppendFormat("\n{0}:{1}", GetRoleName(CustomRoles.HASFox), CustomRoles.HASFox.GetCount());
            if (CustomRoles.HASTroll.IsEnable()) sb.AppendFormat("\n{0}:{1}", GetRoleName(CustomRoles.HASTroll), CustomRoles.HASTroll.GetCount());
            SendMessageAutoSplit(sb.ToString(), true, title, PlayerId);
            sb.Clear().Append(GetString("Settings")).Append(':');
            sb.Append(GetString("HideAndSeek"));
            SendMessageAutoSplitAndClearSB(PlayerId, sb, title, formatTag);
        }
        else if (Options.IsCCMode)
        {
            CatchCat.Infomation.ShowSetting(sb);
            SendMessageAutoSplitAndClearSB(PlayerId, sb, title, formatTag);
        }
        else
        {
            //if (Options.IsONMode)
            //{
            //    sb.Append(GetString("ONInfoWarning")).Append("\n");
            //    sb.Append(GetString("Settings")).Append(":");
            //    foreach (var role in Options.CustomRoleCounts)
            //    {
            //        if (role.Key.IsEnable() && role.Key.IsOneNightRoles())
            //        {
            //            sb.Append($"\n【{GetRoleName(role.Key)}×{role.Key.GetCount()}】\n");
            //            ShowChildrenSettings(Options.CustomRoleSpawnChances[role.Key], ref sb);
            //            var text = sb.ToString();
            //            sb.Clear().Append(text);
            //        }
            //    }
            //}
            //else
            {
                if (filter == null)
                {
                    sb.AppendFormat("<size={0}>", ActiveSettingsSize);

                    formatTag = "<size=65%><line-height=1.5pic>";
                    sb.AppendFormat("<size={0}>【{1}: {2}】\n<line-height=1.5pic>", "65%", RoleAssignManager.OptionAssignMode.GetName(true), RoleAssignManager.OptionAssignMode.GetString());
                    if (roleAssignRandomMode)
                    {
                        ShowChildrenSettings(RoleAssignManager.OptionAssignMode, ref sb);
                    }
                    sb.Append("\n</line-height></size>");
                    SendMessageAutoSplitAndClearSB(PlayerId, sb, title, formatTag);
                }

                foreach (var role in Options.CustomRoleCounts.Keys)
                {
                    if (!role.IsEnable() || role is CustomRoles.HASFox or CustomRoles.HASTroll
                        || role.IsCCRole() /*|| role.Key.IsONRole()*/ || !MatchesTeam(role, filter))
                    {
                        continue;
                    }

                    formatTag = "<size=85%>";
                    sb.Append(formatTag);
                    if (role.IsAddOn() || role.IsOtherAddOn())
                    {
                        sb.Append("<color=#c71585>○</color>");
                    }
                    else if (role.GetCustomRoleTypes() == CustomRoleTypes.Unit)
                    {
                        sb.Append("<color=#7fff00>Ⓤ</color>");
                    }
                    else
                    {
                        sb.Append(GetTeamMark(role, 85, false));
                    }

                    sb.Append($"<u><b>{GetRoleName(role)}</b></u>".Color(GetRoleColor(role).ToReadableColor()));
                    sb.AppendFormat(" x{0}{1}{2}\n", role.GetCount(), role.IsPairRole() ? GetString("Pair") : "", roleAssignRandomMode ? $"</size><size=70%> ({role.GetChance()}%)</size>" : "");

                    formatTag = "<size=65%><line-height=1.5pic>";
                    sb.Append(formatTag);
                    ShowChildrenSettings(Options.CustomRoleSpawnChances[role], ref sb);
                    sb.Append("</line-height>\n</size>");

                    SendMessageAutoSplitAndClearSB(PlayerId, sb, formatTag: formatTag);
                }
            }

            formatTag = "<size=65%><line-height=1.5pic>";
            // 陣営を指定した時は、役職以外の設定は出さない
            foreach (var opt in OptionItem.AllOptions.Where(x => filter == null && x.GetBool() && x.Parent == null && x.Id >= 100000 && !x.IsHiddenOn(Options.CurrentGameMode)))
            {
                // 常時表示しないオプション
                if (Options.NotShowOption(opt.Name)) continue;

                // アクティブマップ毎に表示しないオプション
                if (opt.Name == "MapOption_Skeld" && !Options.IsActiveSkeld) continue;
                if (opt.Name == "MapOption_MiraHQ" && !Options.IsActiveMiraHQ) continue;
                if (opt.Name == "MapOption_Polus" && !Options.IsActivePolus) continue;
                if (opt.Name == "MapOption_Airship" && !Options.IsActiveAirship) continue;
                if (opt.Name == "MapOption_Fungle" && !Options.IsActiveFungle) continue;

                if (opt.Name is "NameChangeMode" && Options.GetNameChangeModes() != NameChange.None)
                {
                    sb.Append($"<size=72%>◆<u>{opt.GetName(true)}</u> ：{opt.GetString()}\n</size>");
                }
                else if (opt.Name is "SyncColorMode" && Options.GetSyncColorMode() != SyncColorMode.None)
                {
                    sb.Append($"<size=72%>◆<u>{opt.GetName(true)}</u> ：{opt.GetString()}\n</size>");
                }
                else
                {
                    sb.Append($"<size=72%>◆<u>{opt.GetName(true)}</u>\n</size>");
                }

                sb.Append(formatTag);
                ShowChildrenSettings(opt, ref sb);
                sb.Append("</line-height>\n</size>");
            }
            if (sb.Length > formatTag.Length)
            {
                SendMessageAutoSplitAndClearSB(PlayerId, sb, formatTag: formatTag);
            }
        }
    }

    public static void CopyCurrentSettings()
    {
        var sb = new StringBuilder();
        if (Options.HideGameSettings.GetBool() && !AmongUsClient.Instance.AmHost)
        {
            ClipboardHelper.PutClipboardString(GetString("Message.HideGameSettings"));
            return;
        }
        sb.Append($"━━━━━━━━━━━━【{GetString("Roles")}】━━━━━━━━━━━━");
        foreach (var role in Options.CustomRoleCounts)
        {
            if (!role.Key.IsEnable() || role.Key is CustomRoles.HASFox or CustomRoles.HASTroll
                || role.Key.IsCCRole() /*|| role.Key.IsONRole()*/) continue;

            if (role.Key.IsAddOn() || role.Key.IsOtherAddOn())
                sb.Append($"\n〖{GetRoleName(role.Key)}×{role.Key.GetCount()}〗\n");
            else
                sb.Append($"\n【{GetRoleName(role.Key)}×{role.Key.GetCount()}】\n");
            ShowChildrenSettings(Options.CustomRoleSpawnChances[role.Key], ref sb);
            var text = sb.ToString();
            sb.Clear().Append(text.RemoveHtmlTags());
        }
        sb.Append($"━━━━━━━━━━━━【{GetString("Settings")}】━━━━━━━━━━━━");
        foreach (var opt in OptionItem.AllOptions.Where(x => x.GetBool() && x.Parent == null && x.Id >= 100000 && !x.IsHiddenOn(Options.CurrentGameMode)))
        {
            if (!Options.NotShowOption(opt.Name))
                sb.Append($"\n【{opt.GetName(true)}】\n");
            ShowChildrenSettings(opt, ref sb);
            var text = sb.ToString();
            sb.Clear().Append(text.RemoveHtmlTags());
        }
        sb.Append($"━━━━━━━━━━━━━━━━━━━━━━━━━━━━━");
        ClipboardHelper.PutClipboardString(sb.ToString());
    }
    // Now Role
    public static void ShowActiveRoles(byte PlayerId = byte.MaxValue, TabGroup? filter = null)
    {
        if (Options.HideGameSettings.GetBool() && PlayerId != byte.MaxValue)
        {
            SendMessageAutoSplit(GetString("Message.HideGameSettings"), true, sendTo: PlayerId);
            return;
        }

        bool roleAssignRandomMode = RoleAssignManager.OptionAssignMode.GetBool();
        string formatTag = $"<size=80%><line-height=1.8pic>";
        var sb = new StringBuilder();

        //if (Options.IsONMode) sb.Append("\n").Append(GetString("ONInfoWarning")).Append("\n");
        if (filter == null && Options.EnableGM.GetBool())
        {
            sb.AppendFormat("{0}{1} ：{2}</size>\n</line-height>", formatTag, $"<color={GetRoleColorCode(CustomRoles.GM)}>{GetRoleName(CustomRoles.GM)}</color>", Options.EnableGM.GetString());
        }
        // TOHY独自のMODゲームモードがあるため各モードに分けてに書き換え
        if (Options.CurrentGameMode != CustomGameMode.Standard)
        {
            CustomRoles[] targetRoles = Array.Empty<CustomRoles>();
            if (Options.IsHASMode) targetRoles = CustomRolesHelper.AllHASRoles;
            else if (Options.IsCCMode) targetRoles = CustomRolesHelper.AllCCRoles.Where(role => role.IsCCLeaderRoles()).ToArray();
            //else if (Options.IsONMode) targetRoles = CustomRolesHelper.AllONRoles;

            sb.Append(formatTag);
            foreach (CustomRoles role in targetRoles)
            {
                if (!role.IsEnable()) continue;

                // 役職名表示
                sb.Append($" {GetRoleName(role)}".Color(GetRoleColor(role)));
                // 確率＆人数
                sb.Append($" x{role.GetCount()}\n");
            }
            SendMessageAutoSplitAndClearSB(PlayerId, sb, $"【{GetString("Roles")}】".Color(Color.yellow), formatTag);
        }
        else
        {
            sb.Append(formatTag);
            foreach (CustomRoles role in CustomRolesHelper.AllStandardRoles)
            {
                if (!role.IsEnable() || !MatchesTeam(role, filter)) continue;
                // バニラ役職(元)は反映させないので表示させない
                if (role.IsVanilla()) continue;

                // 陣営ごとのマーク
                if (role.GetCustomRoleTypes() == CustomRoleTypes.Unit)
                {
                    sb.Append("<color=#7fff00>Ⓤ</color>");
                }
                else
                {
                    sb.Append(GetTeamMark(role, 80, false));
                }

                // 役職名表示
                sb.Append($" {GetRoleName(role)}".Color(GetRoleColor(role)));
                // 確率＆人数
                sb.AppendFormat(" x{0}{1}{2}\n", role.GetCount(), role.IsPairRole() ? GetString("Pair") : "", roleAssignRandomMode ? $"<size=70%> ({role.GetChance()}%)</size>" : "");
            }
            SendMessageAutoSplitAndClearSB(PlayerId, sb, $"【{GetString("Roles")}】".Color(Color.yellow), formatTag);

            formatTag = $"<size=70%><line-height=1.5pic>";
            sb.Append(formatTag);
            foreach (CustomRoles role in CustomRolesHelper.AllAddOnRoles)
            {
                if (!role.IsEnable() || !MatchesTeam(role, filter)) continue;

                // 陣営ごとのマーク
                sb.Append("<color=#ee82ee>○</color>");
                // 役職名表示
                sb.Append($" {GetRoleName(role)}".Color(GetRoleColor(role)));
                // 確率＆人数
                sb.AppendFormat(" x{0}{1}\n", role.GetCount(), roleAssignRandomMode ? $"<size=65%> ({role.GetChance()}%)</size>" : "");
            }
            if (sb.Length > formatTag.Length)
            {
                SendMessageAutoSplitAndClearSB(PlayerId, sb, string.Empty, formatTag);
            }
        }
    }

    /// <summary>
    /// /a r [陣営]: 今の設定に入っているかに関係なく、その陣営の役職を全部表示する。
    /// 設定画面に出ない役職(非表示のネタ役・非表示のバニラ役・隠している役職)は出さない。入っている役職には人数を付ける
    /// </summary>
    public static void ShowAllRoles(byte PlayerId = byte.MaxValue, TabGroup? filter = null)
    {
        string formatTag = "<size=80%><line-height=1.8pic>";
        var sb = new StringBuilder();
        sb.Append(formatTag);
        var count = 0;
        IEnumerable<CustomRoles> roles = filter == TabGroup.Addons
            ? CustomRolesHelper.AllAddOnRoles
            : CustomRolesHelper.AllStandardRoles.Concat(filter == null ? CustomRolesHelper.AllAddOnRoles : Array.Empty<CustomRoles>());
        foreach (var role in roles)
        {
            if (role.IsVanilla() || !MatchesTeam(role, filter)) continue;
            if (!Options.CustomRoleSpawnChances.TryGetValue(role, out var spawn)) continue;
            if (spawn.IsHiddenOn(Options.CurrentGameMode)) continue;
            if (Modules.JokeRoles.IsDisabled(role) || Modules.VanillaRoles.IsDisabled(role) || Modules.WerewolfMode.IsDisabled(role)) continue;

            if (role.IsAddOn()) sb.Append("<color=#ee82ee>○</color>");
            else if (role.GetCustomRoleTypes() == CustomRoleTypes.Unit) sb.Append("<color=#7fff00>Ⓤ</color>");
            else sb.Append(GetTeamMark(role, 80, false));
            sb.Append($" {GetRoleName(role)}".Color(GetRoleColor(role)));
            if (role.IsEnable()) sb.Append($"<size=70%> (x{role.GetCount()})</size>");
            sb.Append('\n');
            count++;
        }
        if (count == 0) sb.Append("役職がありません\n");
        var title = filter == null ? "【全ての役職】" : $"【全ての役職: {TeamFilterName(filter.Value)}】";
        SendMessageAutoSplitAndClearSB(PlayerId, sb, title.Color(Color.yellow), formatTag);
    }
    private static string TeamFilterName(TabGroup tab) => tab switch
    {
        TabGroup.ImpostorRoles => "インポスター",
        TabGroup.MadmateRoles => "マッドメイト",
        TabGroup.CrewmateRoles => "クルー",
        TabGroup.NeutralRoles => "ニュートラル",
        TabGroup.UnitRoles => "コンビ",
        TabGroup.Addons => "属性",
        _ => tab.ToString(),
    };

    public static void ShowChildrenSettings(OptionItem option, ref StringBuilder sb, int deep = 0)
    {
        foreach (var opt in option.Children.Select((v, i) => new { Value = v, Index = i + 1 }))
        {
            if (opt.Value.Name == "Maximum") continue;//Maximumの項目は飛ばす
            if (opt.Value.Parent.Name == "displayComingOut%type%" && !opt.Value.GetBool()) continue;

            if (opt.Value.Parent.Name == "AddOnBuffAssign" && !opt.Value.GetBool()) continue;
            if (opt.Value.Parent.Name == "AddOnBuffAssign%role%" && !opt.Value.GetBool()) continue;
            if (opt.Value.Parent.Name == "AddOnDebuffAssign" && !opt.Value.GetBool()) continue;
            if (opt.Value.Parent.Name == "AddOnDebuffAssign%role%" && !opt.Value.GetBool()) continue;
            if (opt.Value.Parent.Name == "SkinControle" && !opt.Value.GetBool()) continue;
            if (opt.Value.Parent.Name == "DisableTasks" && !opt.Value.GetBool()) continue;
            if (opt.Value.Parent.Name == "EvilHackerFixedRole" && !opt.Value.GetBool()) continue;

            if (deep > 0)
            {
                sb.Append(string.Concat(Enumerable.Repeat("┃", Mathf.Max(deep - 1, 0))));
                sb.Append(opt.Index == option.Children.Count ? "┗ " : "┣ ");
            }
            sb.Append($"{opt.Value.GetName(true)} ：{opt.Value.GetString()}\n");
            if (opt.Value.GetBool()) ShowChildrenSettings(opt.Value, ref sb, deep + 1);
        }
    }
    public static void ShowVanillaSetting(byte PlayerId = byte.MaxValue)
    {
        string formatTag = $"<size=70%><line-height=1.6pic>";

        StringBuilder message = new();
        message.Append(formatTag);
        foreach (var s in GameOptionsManager.Instance.CurrentGameOptions.ToHudString(GameData.Instance ? GameData.Instance.PlayerCount : 10))
        {
            if (s == '科') break;
            message.Append(s);
        }
        SendMessageAutoSplit(message.ToString(), true, "【Vanilla Setting】", PlayerId, formatTag);
    }

    public static void ShowLastResult(byte PlayerId = byte.MaxValue)
    {
        if (AmongUsClient.Instance.IsGameStarted)
        {
            SendMessageAutoSplit(GetString("CantUse.lastresult"), true, sendTo: PlayerId);
            return;
        }
        var sb = new StringBuilder();
        var winnerColor = ((CustomRoles)CustomWinnerHolder.WinnerTeam).GetRoleInfo()?.RoleColor ?? Palette.DisabledGrey;

        sb.Append("""<align="center">""");
        sb.Append("<size=120%>").Append(GetString("LastResult")).Append("</size>").Append('\n');
        sb.Append(SetEverythingUpPatch.LastWinsText.Mark(winnerColor, false)).Append('\n');
        sb.Append("</align>");

        string formatTag = $"<size=70%><line-height=1.6pic>";

        sb.Append(formatTag);
        List<byte> cloneRoles = new(PlayerState.AllPlayerStates.Keys);
        foreach (var id in Main.winnerList)
        {
            sb.Append($"★ ".Color(winnerColor)).Append(SummaryTexts(id, true)).Append('\n');
            cloneRoles.Remove(id);
        }
        SendMessageAutoSplitAndClearSB(PlayerId, sb, formatTag: formatTag);

        sb.Append(formatTag);
        foreach (var id in cloneRoles)
        {
            sb.Append($"　 ").Append(SummaryTexts(id, true)).Append('\n');
        }
        SendMessageAutoSplitAndClearSB(PlayerId, sb, formatTag: formatTag);
    }
    public static void ShowKillLog(byte PlayerId = byte.MaxValue)
    {
        string formatTag = $"<size=70%><line-height=1.6pic>";

        if (GameStates.IsInGame)
        {
            SendMessageAutoSplit($"{formatTag}{GetString("CantUse.killlog")}", true, "", PlayerId, formatTag);
            return;
        }
        SendMessageAutoSplit($"{formatTag}{EndGamePatch.KillLog}", true, "", PlayerId, formatTag);
    }

    public static string GetTeamMark(CustomRoles role, int sizePer, bool sizeTag = true)
    {
        string text = "　";
        if (role.IsImpostor()) text = "<color=#ff1919>Ⓘ</color>";
        else if (role.IsMadmate()) text = "<color=#ff4500>Ⓜ</color>";
        else if (role.IsCrewmate()) text = "<color=#7ee6e6>Ⓒ</color>";
        else if (role.IsNeutral()) text = "<color=#ffa500>Ⓝ</color>";

        return sizeTag ? $"<size={sizePer}%>{text}</size>" : text;
    }

    public static void ShowHelp()
    {
        string formatTag = $"<size=70%><line-height=1.6pic>";
        StringBuilder sb = new();

        sb.Append(formatTag);
        sb.Append(GetString("CommandList"));
        sb.Append("\n<color=#b4e6a0>■ みんなが使えるコマンド</color>");
        sb.Append("\n/guide ・ /g - はじめての人向けの「まずはこれだけ」");
        sb.Append("\n/card ・ /mc - やることカード(自分の役職の勝ち方・ボタン・気をつけること)");
        sb.Append($"\n/lastresult - {GetString("Command.lastresult")}");
        sb.Append($"\n/kl - {GetString("Command.killlog")}");
        sb.Append($"\n/now - {GetString("Command.now")}");
        sb.Append($"\n/h now - {GetString("Command.h_now")}");
        sb.Append("\n/a r <陣営> - その陣営の全ての役職を表示(設定に入っていない役職も)");
        sb.Append($"\n/h roles {GetString("Command.h_roles")}");
        sb.Append($"\n/h addons {GetString("Command.h_addons")}");
        sb.Append($"\n/h modes {GetString("Command.h_modes")}");
        sb.Append($"\n/m - {GetString("Command.myrole")}");
        sb.Append($"\n/t <名前> - {GetString("Command.template")}");
        sb.Append($"\n/vo - {GetString("Command.voice")}");
        sb.Append($"\n/kf - {GetString("Command.killflash")}");
        sb.Append($"\n/c <色> <内容> - {GetString("Command.privatemessage")}");
        sb.Append("\n/tc <内容> - 自分の陣営の仲間だけに送る(インポスター・ジャッカル・トナカイ)");
        sb.Append("\n/lc <内容> - ラバーズの相手だけに送る");
        sb.Append("\n/zeus ・ /zs <役職名> - ゼウスの天罰の役職を指定(会議中)");
        sb.Append("\n/co <役職名> - 全員に CO を出す");
        sb.Append("\n/cl - これまでの CO の一覧");
        sb.Append("\n/timer - ロビーが閉じるまでの残り時間");
        sb.Append("\n/ready - 準備OK(もう一度で取り消し)。ホストも含めて全員そろうと自動で開始");
        sb.Append($"\n/add <役職名> - 指定闇鍋で好きな役職を入れる(ロビーのみ)");
        sb.Append("\n/vote ・ /vt <番号> - ロビー投票に投票する");
        sb.Append("\n/rc <陣営> - 自分の役職図鑑(引いたことのある役職)。陣営は省略可(ロビーのみ)");
        sb.Append("\n/award ・ /aw - 自分の称号");
        sb.Append("\n/stats ・ /st - 自分の統計(試合数・勝率・キル数など)");
        sb.Append("\n/teamstats ・ /ts - 陣営ごとの勝率(人数別)");
        sb.Append("\n/hp <陣営> - 次の試合でその陣営(I・M・C・N)が少しだけ当たりやすくなる(ロビーのみ)");

        sb.Append("\n\n<color=#ffb347>■ ホスト用コマンド</color>");
        sb.Append("\n/map ・ /gr - マップ・ゲームルールの一覧(ロビー投票)");
        sb.Append("\n/select ・ /sl <番号,番号> ・ /sl all - 投票にかけるものを選んで投票を始める");
        sb.Append("\n/vote end ・ /ve - 投票を締め切って結果を反映する");
        sb.Append("\n/force ・ /fc <役職名> - その役職を毎試合必ず出す(もう一度で解除・/fc だけで一覧)");
        sb.Append("\n/report ・ /rp <内容> - Discord のバグ報告に送る(試合のログ付き。モデレーターも使える)");
        sb.Append("\n<size=90%>(モデレーターのコマンドは、ホストはいつでも全部使える)</size>");
        sb.Append("\n/mod <ID・色・名前> - モデレーターに追加・解除(/mod だけで一覧)");
        sb.Append("\n/kick ・ /ban <ID・色・名前> - キック・BAN");
        sb.Append("\n/say <内容> - ホストとしてお知らせを出す");
        sb.Append($"\n/end - 廃村にする(Shift+Enter+L と同じ)");
        sb.Append($"\n/mf - 会議を即座に終了する(Shift+Enter+M と同じ)");
        sb.Append("\n/fm - 強制会議");
        sb.Append("\n/ms - 会議を強制スキップする(誰も追放されない)");
        sb.Append("\n/revive ・ /rv <ID・色・名前> - 死んだ人を生き返らせる(ホストだけ・テスト用)");
        sb.Append("\n/start <秒> - 開始 ・ /cs - 開始を止める");
        sb.Append("\n/kill <色・ID・名前> - その人を強制的に死亡させる(試合中)");
        sb.Append($"\n/brackout ・ /bo - {GetString("Command.killflashall")}");
        sb.Append($"\n/rename <名前> - {GetString("Command.rename")}");
        sb.Append("\n/hidename <文字> - 部屋のコードを隠す時の文字");
        sb.Append("\n/mw <秒> - メッセージを送る間隔");
        sb.Append($"\n/winner - {GetString("Command.winner")}");
        sb.Append($"\n/dump - {GetString("Command.dump")}");
        sb.Append("\n/version - 参加者の MOD のバージョン");

        sb.Append($"\n\n陣営で絞り込み: /n ・ /n r ・ /a r ・ /h n の後ろに I M C N U A (例: /n r i)");
        sb.Append($"\n\n視界が暗転した参加者が発生した場合は、\nチャットコマンド[/brackout・/bo]か、左Control,K,Lを同時に押下してください");

        SendMessageAutoSplit(sb.ToString(), true);
    }

    /// <summary>ホスト以外の参加者向けのコマンド一覧(本人にだけ送る)</summary>
    public static void ShowPlayerHelp(byte playerId)
    {
        string formatTag = $"<size=70%><line-height=1.6pic>";
        StringBuilder sb = new();

        sb.Append(formatTag);
        sb.Append(GetString("CommandList"));
        sb.Append("\n/guide ・ /g - はじめての人向けの「まずはこれだけ」");
        sb.Append("\n/card ・ /mc - やることカード(自分の役職の勝ち方・ボタン・気をつけること)");
        sb.Append($"\n/l - {GetString("Command.lastresult")}");
        sb.Append($"\n/kl - {GetString("Command.killlog")}");
        sb.Append($"\n/n - {GetString("Command.now")}");
        sb.Append($"\n/n r - {GetString("Command.n_roles")}");
        sb.Append($"\n/n v - {GetString("Command.n_vanilla")}");
        sb.Append("\n/a r - 全ての役職を表示(設定に入っていない役職も)");
        sb.Append($"\n/h n - {GetString("Command.h_now")}");
        sb.Append($"\n/h r {GetString("Command.h_roles")}");
        sb.Append($"\n/m - {GetString("Command.myrole")}");
        sb.Append($"\n/t <名前> - {GetString("Command.template")}");
        sb.Append($"\n/vo - {GetString("Command.voice")}");
        sb.Append($"\n/kf - {GetString("Command.killflash")}");
        sb.Append($"\n/c <色> <内容> - {GetString("Command.privatemessage")}");
        sb.Append("\n/tc <内容> - 自分の陣営の仲間だけに送る(インポスター・ジャッカル・トナカイ)");
        sb.Append("\n/lc <内容> - ラバーズの相手だけに送る");
        sb.Append("\n/zeus ・ /zs <役職名> - ゼウスの天罰の役職を指定(会議中)");
        sb.Append("\n/co <役職名> - 全員に CO を出す");
        sb.Append("\n/cl - これまでの CO の一覧");
        sb.Append("\n/timer - ロビーが閉じるまでの残り時間");
        sb.Append("\n/ready - 準備OK(もう一度で取り消し)。ホストも含めて全員そろうと自動で開始");
        sb.Append("\n/rename <名前> - ロビーで自分の名前を変える");
        sb.Append("\n/add <役職名> - 指定闇鍋で好きな役職を入れる(ロビーのみ)");
        sb.Append("\n/vote ・ /vt <番号> - ロビー投票に投票する");
        sb.Append("\n/rc <陣営> - 自分の役職図鑑(引いたことのある役職)。陣営は省略可(ロビーのみ)");
        sb.Append("\n/award ・ /aw - 自分の称号");
        sb.Append("\n/stats ・ /st - 自分の統計(試合数・勝率・キル数など)");
        sb.Append("\n/teamstats ・ /ts - 陣営ごとの勝率(人数別)");
        sb.Append("\n/hp <陣営> - 次の試合でその陣営(I・M・C・N)が少しだけ当たりやすくなる(ロビーのみ)");
        sb.Append("\n\n<color=#ffd84d>陣営で絞り込み</color>: /n ・ /n r ・ /a r ・ /h n の後ろに");
        sb.Append("\n I(インポスター) M(マッド) C(クルー) N(ニュートラル) U(コンビ) A(属性)");
        sb.Append("\n(例) /n r i ・ /a r c ・ /h n c");
        sb.Append("\n\n先頭に /cmd を付けると、打った文が他の人に見えません");
        if (Modules.Moderator.IsModerator(GetPlayerById(playerId))) sb.Append(Modules.Moderator.HelpText());

        SendMessageAutoSplit(sb.ToString(), true, sendTo: playerId);
    }

    private static void SendMessageAutoSplitAndClearSB(byte PlayerId, StringBuilder sb, string title = "", string formatTag = "")
    {
        bool showTitle = title != string.Empty;
        SendMessageAutoSplit(sb.ToString(), showTitle, title, PlayerId, formatTag);
        sb.Clear();
    }

    /*public static void SendMessage(string text, byte sendTo = byte.MaxValue, string title = "")
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (title == "") title = "<color=#aaaaff>" + GetString("DefaultSystemMessageTitle") + "</color>";
        else title = title.Color(Color.white);

        Logger.Info($"[MessagesToSend.Add] sendTo: {sendTo}", "SendMessage");
        Main.MessagesToSend.Add(($"<align={"left"}><size=90%>{text}</size></align>", sendTo, $"<align={"left"}>{title}</align>", false));
    }*/
    public static void SendMessageAutoSplit(string text, bool showTitle, string title = "", byte sendTo = byte.MaxValue, string formatTag = "<size=70%><line-height=1.6pic>")
    {
        if (!AmongUsClient.Instance.AmHost) return;
        sendTo = Modules.HostPrivateCommand.Redirect(sendTo); // TOH_Zero: ホストの /cmd 付きコマンドは全員に出さない

        const int MAX_LENGTH = 320;
        const int MAX_LINES = 13;
        // 1行が長すぎると下の分割では切れず、1パケットの上限(1200バイト)を超えちゃうようなので
        const int MAX_LINE_BYTES = 900;
        const string FORMAT_TAG_START = "<align=left><color=#ffffff>";

        string titleText = (title == "") ? $"<color=#aaaaff>{GetString("DefaultSystemMessageTitle")}</color>" : title;

        string fullText;
        if (showTitle)
        {
            fullText = $"{FORMAT_TAG_START}{titleText}\n{text}";
        }
        else
        {
            fullText = $"{FORMAT_TAG_START}{text}";
        }

        // 一回の送信で収まる場合はそのまま送信
        if (fullText.Length <= MAX_LENGTH && (fullText.Split("\n")?.Length ?? 0) <= MAX_LINES
            && Encoding.UTF8.GetByteCount(fullText) <= MAX_LINE_BYTES)
        {
            Main.MessagesToSend.Add((fullText, sendTo, "", true));
            return;
        }

        var lines = new List<string>();
        foreach (var line in text.Split("\n"))
        {
            lines.AddRange(SplitLineByBytes(line, MAX_LINE_BYTES));
        }
        var chunk = new List<string>();

        bool showedTitle = false;
        bool firstSending = true;

        for (int i = 0; i < lines.Count; i++)
        {
            chunk.Add(lines[i]);

            string chunkText;
            if (showTitle && !showedTitle)
            {
                chunkText = firstSending ?
                    $"{FORMAT_TAG_START}{titleText}\n{string.Join("\n", chunk)}"
                    : $"{FORMAT_TAG_START}{titleText}\n{formatTag}{string.Join("\n", chunk)}";
            }
            else
            {
                chunkText = firstSending ? $"{FORMAT_TAG_START}{string.Join("\n", chunk)}"
                    : $"{FORMAT_TAG_START}{formatTag}{string.Join("\n", chunk)}";
            }

            bool willExceed = chunkText.Length > MAX_LENGTH || chunk.Count > MAX_LINES
                || Encoding.UTF8.GetByteCount(chunkText) > MAX_LINE_BYTES;
            if (willExceed)
            {
                string sendText = string.Empty;

                if (chunk.Count == 1)
                {
                    sendText = chunkText;
                    chunk.Clear();
                }
                else
                {
                    var sendRaw = string.Join("\n", chunk.Take(chunk.Count - 1));
                    if (showTitle && !showedTitle)
                    {
                        sendText = firstSending ? $"{FORMAT_TAG_START}{titleText}\n{sendRaw}"
                            : $"{FORMAT_TAG_START}{titleText}\n{formatTag}{sendRaw}";
                    }
                    else
                    {
                        sendText = firstSending ? $"{FORMAT_TAG_START}{sendRaw}"
                            : $"{FORMAT_TAG_START}{formatTag}{sendRaw}";
                    }
                    var last = chunk.Last();
                    chunk.Clear();
                    chunk.Add(last);
                }

                if (HasVisibleText(sendText))
                {
                    Main.MessagesToSend.Add((RemoveFirstNewLine(sendText), sendTo, "", true));
                    showedTitle = true;
                    firstSending = false;
                }
            }
        }

        // 残りを送信
        if (chunk.Count > 0)
        {
            string finalText;
            var finalRaw = string.Join("\n", chunk);
            if (showTitle && !showedTitle)
            {
                finalText = firstSending ? $"{FORMAT_TAG_START}{titleText}\n{finalRaw}"
                    : $"{FORMAT_TAG_START}{titleText}\n{formatTag}{finalRaw}";
            }
            else
            {
                finalText = firstSending ? $"{FORMAT_TAG_START}{finalRaw}"
                    : $"{FORMAT_TAG_START}{formatTag}{finalRaw}";
            }

            if (HasVisibleText(finalRaw))
            {
                Main.MessagesToSend.Add((RemoveFirstNewLine(finalText), sendTo, "", true));
            }
        }
    }
    private static List<string> SplitLineByBytes(string line, int maxBytes)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(line) || Encoding.UTF8.GetByteCount(line) <= maxBytes)
        {
            result.Add(line);
            return result;
        }

        var sb = new StringBuilder();
        var bytes = 0;
        var inTag = false;
        for (int i = 0; i < line.Length; i++)
        {
            var charLength = char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1;
            var piece = line.Substring(i, charLength);
            var pieceBytes = Encoding.UTF8.GetByteCount(piece);

            if (line[i] == '<') inTag = true;
            if (!inTag && sb.Length > 0 && bytes + pieceBytes > maxBytes)
            {
                result.Add(sb.ToString());
                sb.Clear();
                bytes = 0;
            }
            sb.Append(piece);
            bytes += pieceBytes;
            if (line[i] == '>') inTag = false;

            i += charLength - 1;
        }
        if (sb.Length > 0) result.Add(sb.ToString());
        return result;
    }

    private static bool HasVisibleText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        string withoutTags = Regex.Replace(text, "<.*?>", "");
        withoutTags = withoutTags.Replace("\r", "").Replace("\n", "").Replace("\t", "");
        return !string.IsNullOrWhiteSpace(withoutTags);
    }

    private static string RemoveFirstNewLine(string text)
    {
        int tagEndIndex = 0;

        while (tagEndIndex < text.Length && text[tagEndIndex] == '<')
        {
            int closeIndex = text.IndexOf('>', tagEndIndex);

            if (closeIndex < 0)
            {
                break;
            }

            tagEndIndex = closeIndex + 1;
        }

        if (tagEndIndex < text.Length && text[tagEndIndex] == '\n')
        {
            return text.Remove(tagEndIndex, 1);
        }

        return text;
    }

    public static void ApplySuffix()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // ロビーに戻った直後などは自分のプレイヤーがまだ無い(破棄済み)ことがある
        var localPlayer = PlayerControl.LocalPlayer;
        if (localPlayer == null || DataManager.player?.Customization == null) return;
        string name = DataManager.player.Customization.Name;
        if (Main.nickName != "") name = Main.nickName;
        if (AmongUsClient.Instance.IsGameStarted)
        {
            if (Main.nickName == "")
            {
                if (Options.GetNameChangeModes() == NameChange.Color)
                {
                    if (Camouflage.PlayerSkins.TryGetValue(localPlayer.PlayerId, out var skin))
                        name = Palette.GetColorName(skin.ColorId);
                }
            }
        }
        else
        {
            if (Options.IsCCMode)
                name = $"<color={Main.ModColor}>{GetString("CatchCat")}</color>\r\n" + name;
            //else if (Options.IsONMode)
            //    name = $"<color={GetRoleColorCode(CustomRoles.ONVillager)}>TOH_Y {GetString("OneNight")}</color>\r\n" + name;
            else if (AmongUsClient.Instance.IsGamePublic)
                name = $"<color={Main.ModColor}>TownOfHost_Zero v{Main.PluginVersion}</color>\r\n" + name;
            switch (Options.GetSuffixMode())
            {
                case SuffixModes.None:
                    break;
                case SuffixModes.TOH_Y:
                    name += $"\r\n<color={Main.ModColor}>TOH_Zero v{Main.PluginVersion}</color>";
                    break;
                case SuffixModes.Streaming:
                    name += $"\r\n<color={Main.ModColor}>{GetString("SuffixMode.Streaming")}</color>";
                    break;
                case SuffixModes.Recording:
                    name += $"\r\n<color={Main.ModColor}>{GetString("SuffixMode.Recording")}</color>";
                    break;
                case SuffixModes.RoomHost:
                    name += $"\r\n<color={Main.ModColor}>{GetString("SuffixMode.RoomHost")}</color>";
                    break;
                case SuffixModes.OriginalName:
                    name += $"\r\n<color={Main.ModColor}>{DataManager.player.Customization.Name}</color>";
                    break;
            }
        }
        if (name != localPlayer.name && localPlayer.CurrentOutfitType == PlayerOutfitType.Default) localPlayer.RpcSetName(name);
    }
    private static Dictionary<byte, PlayerControl> cachedPlayers = new(15);
    public static PlayerControl GetPlayerById(int playerId) => GetPlayerById((byte)playerId);
    public static PlayerControl GetPlayerById(byte playerId)
    {
        if (cachedPlayers.TryGetValue(playerId, out var cachedPlayer) && cachedPlayer != null)
        {
            return cachedPlayer;
        }
        var player = Main.AllPlayerControls.Where(pc => pc.PlayerId == playerId).FirstOrDefault();
        cachedPlayers[playerId] = player;
        return player;
    }
    public static PlayerControl GetPlayerByColorName(string colorName)
    {
        if (colorName == null) return null;
        return Main.AllPlayerControls.Where(pc =>
                GetColorTypeName(pc.Data.DefaultOutfit.ColorId).ToLower() == colorName.ToLower() ||
                Palette.GetColorName(pc.Data.DefaultOutfit.ColorId).ToLower() == colorName.ToLower()).FirstOrDefault();
    }
    public static string GetColorTypeName(int colorId)
    {
        if (colorId >= 0 && colorId < Palette.ColorNames.Length)
        {
            var name = Palette.ColorNames[colorId].ToString();
            return name[5..];
        }
        return "???";
    }

    public static NetworkedPlayerInfo GetPlayerInfoById(int PlayerId) =>
        GameData.Instance.AllPlayers.ToArray().Where(info => info.PlayerId == PlayerId).FirstOrDefault();
    private static StringBuilder SelfMark = new(20);
    private static StringBuilder SelfSuffix = new(20);
    private static StringBuilder SelfLower = new(20);
    private static StringBuilder TargetMark = new(20);
    private static StringBuilder TargetSuffix = new(20);
    public static void NotifyRoles(bool isForMeeting = false, PlayerControl SpecifySeer = null, bool NoCache = false, bool ForceLoop = false, PlayerControl SpecifyTarget = null)
    {
        // この中で送る名前はためておき、最後にまとめて送る(Modules.NameSender)
        Modules.NameSendStats.OnNotifyRoles();
        Modules.NameSender.BeginBatch();
        try
        {
            NotifyRolesInner(isForMeeting, SpecifySeer, NoCache, ForceLoop, SpecifyTarget);
        }
        finally
        {
            Modules.NameSender.EndBatch();
        }
    }
    private static void NotifyRolesInner(bool isForMeeting, PlayerControl SpecifySeer, bool NoCache, bool ForceLoop, PlayerControl SpecifyTarget)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (Main.AllPlayerControls == null) return;

        //ミーティング中の呼び出しは不正
        if (GameStates.IsMeeting) return;

        if (MushroomMixupUpdateSystemPatch.InSabotage) return; //キノコカオス中は無効

        var logger = Logger.Handler("NotifyRoles");
        // 呼び出し元を調べるのは重いので、ログを出す時だけ(普段は NotifyRoles のログは出さない)
        bool logNotify = Logger.IsEnabled("NotifyRoles");
        if (logNotify)
        {
            var callerMethod = new System.Diagnostics.StackFrame(1, false).GetMethod();
            logger.Info("NotifyRolesが" + callerMethod?.DeclaringType?.FullName + "." + callerMethod?.Name + "から呼び出されました");
        }
        HudManagerPatch.NowCallNotifyRolesCount++;
        HudManagerPatch.LastSetNameDesyncCount = 0;

        var seerList = PlayerControl.AllPlayerControls;
        if (SpecifySeer != null)
        {
            seerList = new();
            seerList.Add(SpecifySeer);
        }
        //seer:ここで行われた変更を見ることができるプレイヤー
        //target:seerが見ることができる変更の対象となるプレイヤー
        foreach (var seer in seerList)
        {
            //seerが落ちているときに何もしない
            if (seer == null || seer.Data.Disconnected) continue;

            string fontSize = isForMeeting ? "1.5" : Main.RoleTextSize.ToString();
            if (isForMeeting && (seer.GetClient().PlatformData.Platform is Platforms.Playstation or Platforms.Switch)) fontSize = "70%";
            if (logNotify) logger.Info("NotifyRoles-Loop1-" + seer.GetNameWithRole() + ":START");

            var seerRole = seer.GetRoleClass();

            //名前の後ろに付けるマーカー
            SelfMark.Clear();

            //seer役職が対象のMark
            SelfMark.Append(seerRole?.GetMark(seer, isForMeeting: isForMeeting));
            //seerに関わらず発動するMark
            SelfMark.Append(CustomRoleManager.GetMarkOthers(seer, isForMeeting: isForMeeting));
            //Lovers
            SelfMark.Append(Lovers.GetMark(seer));
            //report
            if (ReportDeadBodyPatch.DontReportMarkList.Contains(seer.PlayerId))
                SelfMark.Append(ColorString(Palette.Orange, "◀×"));

            //Markとは違い、改行してから追記されます。
            SelfSuffix.Clear();

            //seer役職が対象のSuffix
            SelfSuffix.Append(seerRole?.GetSuffix(seer, isForMeeting: isForMeeting));
            //seerに関わらず発動するSuffix
            SelfSuffix.Append(CustomRoleManager.GetSuffixOthers(seer, isForMeeting: isForMeeting));
            // Management
            if (seer.Is(CustomRoles.Management))
            {
                SelfSuffix.Append(Management.GetSuffix(seer, isForMeeting: isForMeeting));
            }

            //TargetDeadArrow
            if (!isForMeeting) SelfSuffix.Append(TargetDeadArrow.GetDeadBodiesArrow(seer, seer));

            SelfLower.Clear();
            // ベントタスクの対象ベント表示
            SelfLower.Append(VentEnterTask.GetLowerText(seer, isForMeeting: isForMeeting));
            //seer役職が対象のLowerText
            SelfLower.Append(seerRole?.GetLowerText(seer, isForMeeting: isForMeeting));
            SelfLower.Append(PetAbility.GetLowerText(seer, isForMeeting));
            //seerに関わらず発動するLowerText
            var lowerOthers = CustomRoleManager.GetLowerTextOthers(seer, isForMeeting: isForMeeting);
            // ほかの文字(ペット能力の残りなど)とくっつかないように改行を挟む
            if (lowerOthers.Length > 0 && SelfLower.Length > 0) SelfLower.Append('\n');
            SelfLower.Append(lowerOthers);

            //RealNameを取得 なければ現在の名前をRealNamesに書き込む
            string SeerRealName = seer.GetRealName(isForMeeting);

            if (!isForMeeting && (Options.IsCCMode || (MeetingStates.FirstMeeting && Options.ChangeNameToRoleInfo.GetBool())))
                SeerRealName = seer.GetRoleInfo();

            //seerの役職名とSelfTaskTextとseerのプレイヤー名とSelfMarkを合成
            var (enabled, text) = GetRoleNameAndProgressTextData(isForMeeting, seer);
            string SelfRoleName = enabled ? $"<size={fontSize}>{text}</size>" : "";
            string SelfDeathReason = seer.KnowDeathReason(seer) ? DeathReasonText(seer.PlayerId, seer) : "";

            StringBuilder SelfName = new();
            if (!(Options.IsSyncColorMode && isForMeeting && seer.IsAlive())
                || seer.Is(CustomRoles.Workaholic))
            {
                SelfName.Append(SelfRoleName).Append("\r\n");
            }

            Color SelfNameColor = seer.GetRoleColor();

            string t = "";
            //trueRoleNameでColor上書きあればそれにする
            seer.GetRoleClass()?.OverrideShowMainRoleText(ref SelfNameColor, ref t);//colorのみ

            bool selfNameOriginal = true;
            if (seer.Is(CustomRoles.Sending))
            {
                string str = Sending.RealNameChange();
                if (str != string.Empty)
                {
                    SelfName.Append(str);
                    selfNameOriginal = false;
                }
            }
            if (Options.IsSyncColorMode && isForMeeting && seer.IsAlive() &&
                !seer.Is(CustomRoleTypes.Impostor) &&
                !seer.Is(CustomRoles.Workaholic))
            {
                SelfName.Append($"{ColorString(Color.white, SeerRealName)}{SelfDeathReason}{SelfMark}");
            }
            else if (selfNameOriginal)
            {
                SelfName.Append($"{ColorString(SelfNameColor, SeerRealName)}{SelfDeathReason}{SelfMark}");
            }

            if (SelfSuffix.Length != 0)
            {
                SelfName.Append("\r\n").Append($"<size={fontSize}>{SelfSuffix}</size>");
            }
            if (SelfLower.Length != 0)
            {
                SelfName.Append("\r\n").Append($"<size={fontSize}>{SelfLower}</size>");
            }

            if (!isForMeeting) SelfName.Append("\r\n");

            //lobby中のバニラ視点にMOD名/Versionを記載
            //if (GameStates.IsLobby)
            //    SelfName = $"{$"<color={Main.ModColor}>TownOfHost_Y</color> v{Main.PluginVersion}\n\n".Color(Color.white)}</align>"
            //     + $"<line-height=6em>\n</line-height>" + SelfName + "<line-height=6em>\n</line-height>ㅤ";

            // ミーティングテキスト
            string name = MeetingDisplayText.AddTextForVanilla(seer, SelfName.ToString(), SelfSuffix.ToString(), SelfRoleName, isForMeeting);
            // 波動砲のチャージ・ビーム中は、名前を波動砲の絵にする(役職名の行と下の文字は残す。TownOfHost-Pko と同じ並び)
            if (Modules.WaveCannonBeam.TryGetName(seer, seer, isForMeeting, out var waveName))
                name = Modules.WaveCannonBeam.WrapSelfName(waveName, SelfRoleName,
                    Modules.WaveCannonBeam.SelfLower(seer, SelfLower.Length != 0 ? $"<size={fontSize}>{SelfLower}</size>" : ""));
            // 銃・盾を出している間は、名前 1 行だけにする (役職名や下の文字の行があると、絵が上にずれるため・TOH_Zero)
            if (!isForMeeting && Modules.NameArt.HasArt(seer) && selfNameOriginal)
                name = $"{ColorString(SelfNameColor, SeerRealName)}{SelfDeathReason}{SelfMark}";
            name = Modules.NameArt.Decorate(seer, seer, name, isForMeeting); // 名前の上の絵 (執行官の銃など・TOH_Zero)
            //適用
            if (SpecifyTarget == null || SpecifyTarget == seer) seer.RpcSetNamePrivate(name, true, force: NoCache); // SpecifyTarget: その人の名前だけ作り直す (TOH_Zero・軽くするため)

            //seerが死んでいる場合など、必要なときのみ第二ループを実行する
            if (seer.Data.IsDead //seerが死んでいる
                || seer.GetCustomRole().IsImpostor() //seerがインポスター
                || PlayerState.GetByPlayerId(seer.PlayerId).TargetColorData.Count > 0 //seer視点用の名前色データが一つ以上ある
                || seer.Is(CustomRoles.Arsonist)
                || seer.Is(CustomRoles.Lovers)
                || Witch.IsSpelled()
                || Bakery.IsPoisoned()
                || seer.Is(CustomRoles.Executioner)
                || seer.Is(CustomRoles.Doctor) //seerがドクター
                || seer.Is(CustomRoles.Puppeteer)
                || seer.Is(CustomRoles.God)
                || seer.IsNeutralKiller() //seerがキル出来るニュートラル
                || (IsActive(SystemTypes.Electrical) && CustomRoles.Mare.IsEnable())    //メアーが入っていない時は通さない
                || (IsActive(SystemTypes.Comms) && Options.CommsCamouflage.GetBool())   //カモフラオプションがない時は通さない
                || NoCache
                || ForceLoop
                || Modules.WaveCannonBeam.AnyActive
                || Options.IsCCMode
                || Options.GetNameChangeModes() == NameChange.Crew
                || (CustomRoles.Workaholic.IsEnable() && Workaholic.Seen)
                || (seer.Is(CustomRoles.FortuneTeller) && ((FortuneTeller)seer.GetRoleClass()).HasForecastResult())
                || seer.Is(CustomRoles.Sympathizer)
                || seer.Is(CustomRoles.Medic)
                || seer.Is(CustomRoles.GrudgeSheriff)
                || seer.Is(CustomRoles.Totocalcio)
                || seer.Is(CustomRoles.Immoralist)
                // ほかの人の名前に印を付ける Zero の役職(マッドアンノウンの ?・インフェクショナーの ◆・九尾の狐の ◎)
                || seer.Is(CustomRoles.MadUnknown)
                || seer.Is(CustomRoles.Infectioner)
                || seer.Is(CustomRoles.NineTailedFox)
                || seer.Is(CustomRoles.Reindeer) // トナカイからはサンタが分かる
                || seer.Is(CustomRoles.Unconscious) // 信頼のゲージ
                || seer.Is(CustomRoles.Zeus) // 死んだ人の陣営
                || Roles.Crewmate.GuardDog.NeedsOthersNames(seer)
                || Roles.Crewmate.Bestie.NeedsOthersNames(seer)
                || Roles.Neutral.Scarlet.NeedsOthersNames(seer)
                || VentEnterTask.HaveTask(seer)

                || Duelist.CheckNotify(seer)
                )
            {
                foreach (var target in Main.AllPlayerControls)
                {
                    //targetがseer自身の場合は何もしない
                    if (target == seer) continue;
                    if (SpecifyTarget != null && target != SpecifyTarget) continue; // TOH_Zero
                    if (logNotify) logger.Info("NotifyRoles-Loop2-" + target.GetNameWithRole() + ":START");

                    //名前の後ろに付けるマーカー
                    TargetMark.Clear();

                    //seer役職が対象のMark
                    TargetMark.Append(seerRole?.GetMark(seer, target, isForMeeting));
                    //seerに関わらず発動するMark
                    TargetMark.Append(CustomRoleManager.GetMarkOthers(seer, target, isForMeeting));
                    //Lovers
                    TargetMark.Append(Lovers.GetMark(seer, target));

                    //他人の役職とタスクは幽霊が他人の役職を見れるようになっていてかつ、seerが死んでいる場合のみ表示されます。それ以外の場合は空になります。
                    var targetRoleData = GetRoleNameAndProgressTextData(isForMeeting, seer, target);
                    var TargetRoleText = targetRoleData.enabled ? $"<size={fontSize}>{targetRoleData.text}</size>\r\n" : "";

                    TargetSuffix.Clear();
                    //seerに関わらず発動するLowerText
                    TargetSuffix.Append(CustomRoleManager.GetLowerTextOthers(seer, target, isForMeeting: isForMeeting));

                    //seer役職が対象のSuffix
                    TargetSuffix.Append(seerRole?.GetSuffix(seer, target, isForMeeting: isForMeeting));
                    //seerに関わらず発動するSuffix
                    TargetSuffix.Append(CustomRoleManager.GetSuffixOthers(seer, target, isForMeeting: isForMeeting));
                    // 空でなければ先頭に改行を挿入
                    if (TargetSuffix.Length > 0)
                    {
                        TargetSuffix.Insert(0, "\r\n<size={fontSize}>");
                        TargetSuffix.Append("</size>");
                    }

                    //RealNameを取得 なければ現在の名前をRealNamesに書き込む
                    string TargetPlayerName = isForMeeting ? target.GetRealName(true) : Main.AllPlayerNames[target.PlayerId];
                    // マッドアンノウンに姿を変えられた人は、タスク中もほかの人から「？？？」に見せる
                    if (!isForMeeting && Roles.Madmate.MadUnknown.IsDisguised(target.PlayerId)) TargetPlayerName = "？？？";

                    //ターゲットのプレイヤー名の色を書き換えます。
                    TargetPlayerName = TargetPlayerName.ApplyNameColorData(seer, target, isForMeeting);

                    string TargetDeathReason = "";
                    if (seer.KnowDeathReason(target))
                        TargetDeathReason = DeathReasonText(target.PlayerId, seer);

                    if (IsActive(SystemTypes.Comms) && Options.CommsCamouflage.GetBool() && !isForMeeting && !Options.IsSyncColorMode)
                        TargetPlayerName = $"<size=0%>{TargetPlayerName}</size>";

                    //全てのテキストを合成します。
                    string TargetName = $"{TargetRoleText}{TargetPlayerName}{TargetDeathReason}{TargetMark}{TargetSuffix}";

                    // バニラ視点にMOD名/Versionを記載
                    TargetName = MeetingDisplayText.AddTextForVanilla(target, TargetName, TargetSuffix.ToString(), TargetRoleText, isForMeeting);

                    // 波動砲のチャージ・ビーム中は、名前を波動砲の絵にする
                    if (Modules.WaveCannonBeam.TryGetName(seer, target, isForMeeting, out var targetWaveName)) TargetName = targetWaveName;
                    TargetName = Modules.NameArt.Decorate(seer, target, TargetName, isForMeeting); // 名前の上の絵 (執行官の銃など・TOH_Zero)
                    //適用
                    target.RpcSetNamePrivate(TargetName, true, seer, force: NoCache);

                    if (logNotify) logger.Info("NotifyRoles-Loop2-" + target.GetNameWithRole() + ":END");
                }
            }
            if (logNotify) logger.Info("NotifyRoles-Loop1-" + seer.GetNameWithRole() + ":END");
        }
    }
    public static void MarkEveryoneDirtySettings()
    {
        PlayerGameOptionsSender.SetDirtyToAll();
    }
    public static void SyncAllSettings()
    {
        PlayerGameOptionsSender.SetDirtyToAll();
        GameOptionsSender.SendAllGameOptions();
    }
    public static void SyncPlayerSettings()
    {
        PlayerGameOptionsSender.SetDirtyToAll();
        PlayerGameOptionsSender.SendPlayerGameOptions();
    }
    public static void AfterMeetingTasks()
    {
        foreach (var pc in Main.AllAlivePlayerControls)
        {
            var state = PlayerState.GetByPlayerId(pc.PlayerId);
            state.IsBlackOut = false; //ブラックアウト解除
        }
        // 1 つの役職でエラーが起きても、ほかの役職と会議後の処理は続ける
        foreach (var roleClass in CustomRoleManager.AllActiveRoles.Values.ToArray())
            MatchErrors.RunRole(roleClass, "会議後の処理", roleClass.AfterMeetingTasks);
        // 九尾の狐の焼き跡: ターンを減らして出し直す(九尾の狐が死んでいても残りのターンは残す)
        Roles.Neutral.BurnMarks.AfterMeeting();

        ChainShifterAddon.AfterMeetingTasks();
        Roles.Unit.SignalAndCalling.AfterMeetingTasks();
        // 強制会議で減ったホストの緊急ボタンの回数を戻す
        ReportDeadBodyPatch.RestoreHostButtons();
        ReportDeadBodyPatch.KeepHostButtons = -1;
        VentEnterTask.AfterMeetingTasks();

        if (Options.AirShipVariableElectrical.GetBool())
            AirShipElectricalDoors.Initialize();
        DoorsReset.ResetDoors();
    }
    public static void ProtectedFirstPlayer()
    {
        var lists = Main.AllAlivePlayerControls.Where(pc => pc.GetRoleClass() is not IKiller);
        var pc = lists.ElementAtOrDefault(new System.Random().Next(lists.Count()));

        if (pc == null)
        {
            pc = Main.AllAlivePlayerControls.FirstOrDefault();
            // パリン
            Logger.Info($"nullcase:{pc.GetNameWithRole()}に強制守護天使表示", "ForceProtected");
            pc.SetKillCooldown(ForceProtect: true);
        }
        else
        {
            // パリン
            Logger.Info($"{pc.GetNameWithRole()}に強制守護天使表示", "ForceProtected");
            pc.RpcProtectedMurderPlayer();
        }
    }

    public static void SetKillFlashAfterDead(PlayerControl pc, bool isHost = false)
    {
        // ロビーのモデレーターの名前に付く「モデレーター - 」は外して登録する(試合中の名前と合わせる)
        string name = Modules.Moderator.StripPrefix(pc.Data.PlayerName);
        if (!Main.KillFlashAfterDead.Contains(name))
        {
            // 登録
            if (isHost) Main.KillFlashAfterDeadByHost.Value = true;
            Main.KillFlashAfterDead.Add(name);
            SendMessageAutoSplit(string.Format(GetString("Message.KillFlashAfterDeadOn"), name), true, sendTo: pc.PlayerId);
            Logger.Info($"KillFlashAfterDead ON - {name}", "ChatCommand");
        }
        else
        {
            // 解除
            if (isHost) Main.KillFlashAfterDeadByHost.Value = false;
            Main.KillFlashAfterDead.Remove(name);
            SendMessageAutoSplit(string.Format(GetString("Message.KillFlashAfterDeadOff"), name), true, sendTo: pc.PlayerId);
            Logger.Info($"KillFlashAfterDead OFF - {name}", "ChatCommand");
        }
    }
    public static bool CheckKillFlashAfterDead(PlayerControl pc)
    {
        if (pc.IsAlive()) return false;
        string name = pc.Data.PlayerName;
        return Main.KillFlashAfterDead.Contains(name);
    }

    public static void ChangeInt(ref int ChangeTo, int input, int max)
    {
        var tmp = ChangeTo * 10;
        tmp += input;
        ChangeTo = Math.Clamp(tmp, 0, max);
    }
    public static void CountAlivePlayers(bool sendLog = false)
    {
        int AliveImpostorCount = Main.AllAlivePlayerControls.Count(pc => pc.Is(CustomRoleTypes.Impostor));
        if (Main.AliveImpostorCount != AliveImpostorCount)
        {
            Logger.Info("生存しているインポスター:" + AliveImpostorCount + "人", "CountAliveImpostors");
            Main.AliveImpostorCount = AliveImpostorCount;
            LastImpostor.SetSubRole();
            if (AmongUsClient.Instance.AmHost)
            {
                foreach (var pc in Main.AllAlivePlayerControls)
                {
                    if (pc.GetRoleClass() is not BestieWolf) continue;
                    pc.ResetKillCooldown();
                    pc.SyncSettings();
                }
            }
        }

        if (sendLog)
        {
            var sb = new StringBuilder(100);
            foreach (var countTypes in EnumHelper.GetAllValues<CountTypes>())
            {
                var playersCount = PlayersCount(countTypes);
                if (playersCount == 0) continue;
                sb.Append($"{countTypes}:{AlivePlayersCount(countTypes)}/{playersCount}, ");
            }
            sb.Append($"All:{AllAlivePlayersCount}/{AllPlayersCount}");
            Logger.Info(sb.ToString(), "CountAlivePlayers");
        }
    }
    public static string PadRightV2(this object text, int num)
    {
        int bc = 0;
        var t = text.ToString();
        foreach (char c in t) bc += Encoding.GetEncoding("UTF-8").GetByteCount(c.ToString()) == 1 ? 1 : 2;
        return t?.PadRight(Mathf.Max(num - (bc - t.Length), 0));
    }
    public static DirectoryInfo GetLogFolder(bool auto = false)
    {
        var folder = Directory.CreateDirectory($"{Application.persistentDataPath}/TownOfHost_Zero/Logs");
        if (auto)
        {
            folder = Directory.CreateDirectory($"{folder.FullName}/AutoLogs");
        }
        return folder;
    }
    public static void DumpLog()
    {
        var logs = GetLogFolder();
        var filename = CopyLog(logs.FullName);
        OpenDirectory(filename);
        if (PlayerControl.LocalPlayer != null)
            HudManager.Instance?.Chat?.AddChat(PlayerControl.LocalPlayer, Translator.GetString("Message.LogsSavedInLogsFolder"));
    }
    public static void SaveNowLog()
    {
        var logs = GetLogFolder(true);
        // 7日以上前のログを削除
        logs.EnumerateFiles().Where(f => f.CreationTime < DateTime.Now.AddDays(-7)).ToList().ForEach(f => f.Delete());
        CopyLog(logs.FullName);
    }
    public static string CopyLog(string path)
    {
        string t = DateTime.Now.ToString("yyyy-MM-dd_HH.mm.ss");
        string fileName = $"{path}/TownOfHostZero-v{Main.PluginVersion}-{t}.log";
        FileInfo file = new(@$"{System.Environment.CurrentDirectory}/BepInEx/LogOutput.log");
        var logFile = file.CopyTo(fileName);

        /*try
        {
            var workspaceDest = @"D:\\Among Us\\Project Files\\TownOfHost_Y";
            if (!Directory.Exists(workspaceDest)) Directory.CreateDirectory(workspaceDest);

            var destTimestamp = Path.Combine(workspaceDest, $"LogOutput-{t}.log");
            file.CopyTo(destTimestamp, true);

            var destLatest = Path.Combine(workspaceDest, "LogOutput.log");
            file.CopyTo(destLatest, true);
        }
        catch (System.Exception ex)
        {
            Logger.Warn($"LogOutput の追加コピーに失敗しました: {ex.Message}", "CopyLog");
        }*/

        return logFile.FullName;
    }
    public static void OpenLogFolder()
    {
        var logs = GetLogFolder(true);
        OpenDirectory(logs.FullName);
    }
    public static void OpenDirectory(string path)
    {
        Process.Start("Explorer.exe", $"/select,{path}");
    }
    public static string SummaryTexts(byte id, bool isForChat)
    {
        // 全プレイヤー中最長の名前の長さからプレイヤー名の後の水平位置を計算する
        // 1em ≒ 半角2文字
        // 空白は0.5emとする
        // SJISではアルファベットは1バイト，日本語は基本的に2バイト
        var longestNameByteCount = Main.AllPlayerNames.Values.Select(name => name.GetByteCount()).OrderByDescending(byteCount => byteCount).FirstOrDefault();
        //最大11.5emとする(★+日本語10文字分+半角空白)
        var pos = Math.Min(((float)longestNameByteCount / 2) + 1.5f /* ★+末尾の半角空白 */ , 11.5f);

        var builder = new StringBuilder();
        // 切断などで名前や色が消えた人がいても止まらないようにする (TOH_Zero)
        var name = Main.AllPlayerNames.TryGetValue(id, out var n) ? n : "???";
        var color = Main.PlayerColors.TryGetValue(id, out var c) ? c : (Color32)Color.white;
        builder.Append(ColorString(color, name));
        builder.AppendFormat("<pos={0}em>", pos).Append(isForChat ? GetProgressText(id).RemoveColorTags() : GetProgressText(id)).Append("</pos>");
        // "(00/00) " = 4em
        pos += 4f;
        // 試合結果の死因は、キルした人の体の色で色を付ける(誰がキルしたか分かる)
        builder.AppendFormat("<pos={0}em>", pos).Append(GetVitalText(id, true)).Append("</pos>");
        // "Lover's Suicide " = 8em
        // "回線切断 " = 4.5em
        pos += DestroyableSingleton<TranslationController>.Instance.currentLanguage.languageID == SupportedLangs.English ? 8f : 4.5f;
        builder.AppendFormat("<pos={0}em>", pos);
        builder.Append(RoleText.GetRoleNameText(id, true));
        builder.Append("</pos>");
        return builder.ToString();
    }
    public static string RemoveHtmlTags(this string str) => Regex.Replace(str, "<[^>]*?>", "");
    public static string RemoveColorTags(this string str) => Regex.Replace(str, "</?color(=#[0-9a-fA-F]*)?>", "");
    public static void FlashColor(Color color, float duration = 1f)
    {
        var hud = DestroyableSingleton<HudManager>.Instance;
        if (hud.FullScreen == null) return;
        var obj = hud.transform.FindChild("FlashColor_FullScreen")?.gameObject;
        if (obj == null)
        {
            obj = GameObject.Instantiate(hud.FullScreen.gameObject, hud.transform);
            obj.name = "FlashColor_FullScreen";
        }
        hud.StartCoroutine(Effects.Lerp(duration, new Action<float>((t) =>
        {
            obj.SetActive(t != 1f);
            obj.GetComponent<SpriteRenderer>().color = new(color.r, color.g, color.b, Mathf.Clamp01((-2f * Mathf.Abs(t - 0.5f) + 1) * color.a)); //アルファ値を0→目標→0に変化させる
        })));
    }

    public static Sprite LoadSprite(string path, float pixelsPerUnit = 1f)
    {
        Sprite sprite = null;
        try
        {
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(path);
            var texture = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            using MemoryStream ms = new();
            stream.CopyTo(ms);
            ImageConversion.LoadImage(texture, ms.ToArray());
            sprite = Sprite.Create(texture, new(0, 0, texture.width, texture.height), new(0.5f, 0.5f), pixelsPerUnit);
        }
        catch
        {
            Logger.Error($"\"{path}\"の読み込みに失敗しました。", "LoadImage");
        }
        return sprite;
    }


    public static string ColorString(Color32 color, string str) => $"<color=#{color.r:x2}{color.g:x2}{color.b:x2}{color.a:x2}>{str}</color>";
    /// <summary>
    /// Darkness:１の比率で黒色と元の色を混ぜる。マイナスだと白色と混ぜる。
    /// </summary>
    public static Color ShadeColor(this Color color, float Darkness = 0)
    {
        bool IsDarker = Darkness >= 0; //黒と混ぜる
        if (!IsDarker) Darkness = -Darkness;
        float Weight = IsDarker ? 0 : Darkness; //黒/白の比率
        float R = (color.r + Weight) / (Darkness + 1);
        float G = (color.g + Weight) / (Darkness + 1);
        float B = (color.b + Weight) / (Darkness + 1);
        return new Color(R, G, B, color.a);
    }

    /// <summary>
    /// 乱数の簡易的なヒストグラムを取得する関数
    /// <params name="nums">生成した乱数を格納したint配列</params>
    /// <params name="scale">ヒストグラムの倍率 大量の乱数を扱う場合、この値を下げることをお勧めします。</params>
    /// </summary>
    public static string WriteRandomHistgram(int[] nums, float scale = 1.0f)
    {
        int[] countData = new int[nums.Max() + 1];
        foreach (var num in nums)
        {
            if (0 <= num) countData[num]++;
        }
        StringBuilder sb = new();
        for (int i = 0; i < countData.Length; i++)
        {
            // 倍率適用
            countData[i] = (int)(countData[i] * scale);

            // 行タイトル
            sb.AppendFormat("{0:D2}", i).Append(" : ");

            // ヒストグラム部分
            for (int j = 0; j < countData[i]; j++)
                sb.Append('|');

            // 改行
            sb.Append('\n');
        }

        // その他の情報
        sb.Append("最大数 - 最小数: ").Append(countData.Max() - countData.Min());

        return sb.ToString();
    }

    public static void Safe(Action action, string tag)
    {
        try
        {
            action?.Invoke();
        }
        catch (Exception ex)
        {
            Logger.Error($"Safe wrapper caught exception: {ex.Message}", tag);
            Logger.Exception(ex, tag);
        }
    }

    public static bool TryCast<T>(this Il2CppObjectBase obj, out T casted)
    where T : Il2CppObjectBase
    {
        casted = obj.TryCast<T>();
        return casted != null;
    }
    public static int AllPlayersCount => PlayerState.AllPlayerStates.Values.Count(state => state.CountType != CountTypes.OutOfGame);
    public static int AllAlivePlayersCount => Main.AllAlivePlayerControls.Count(pc => !pc.Is(CountTypes.OutOfGame));
    public static bool IsAllAlive => PlayerState.AllPlayerStates.Values.All(state => state.CountType == CountTypes.OutOfGame || !state.IsDead);
    public static int PlayersCount(CountTypes countTypes) => PlayerState.AllPlayerStates.Values.Count(state => state.CountType == countTypes);
    public static int AlivePlayersCount(CountTypes countTypes) => Main.AllAlivePlayerControls.Count(pc => pc.Is(countTypes));
    private const string ActiveSettingsSize = "90%";
    /// <summary>
    /// 安全にキル可能距離を取得します。LogicOptions が null の場合はデフォルト値を返します。
    /// </summary>
    public static float SafeGetKillDistance()
    {
        try
        {
            var gm = GameManager.Instance;
            if (gm == null)
            {
                Logger.Warn("GameManager.Instance が null のため SafeGetKillDistance はデフォルトを返します", "Utils");
                return 0.5f;
            }

            try
            {
                var logic = gm.LogicOptions;
                if (logic == null)
                {
                    Logger.Warn("GameManager.Instance.LogicOptions が null のため SafeGetKillDistance はデフォルトを返します", "Utils");
                    return 0.5f;
                }

                return logic.GetKillDistance();
            }
            catch (System.NullReferenceException ex)
            {
                Logger.Error($"LogicOptions.GetKillDistance で例外: {ex.Message}", "Utils");
                Logger.Exception(ex, "Utils");
                return 0.5f;
            }
            catch (System.Exception ex)
            {
                Logger.Error($"LogicOptions.GetKillDistance で予期しない例外: {ex.Message}", "Utils");
                Logger.Exception(ex, "Utils");
                return 0.5f;
            }
        }
        catch (System.Exception ex)
        {
            Logger.Error($"SafeGetKillDistance の取得で例外: {ex.Message}", "Utils");
            Logger.Exception(ex, "Utils");
            return 0.5f;
        }
    }
}
