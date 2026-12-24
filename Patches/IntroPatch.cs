using System;
using System.Linq;
using System.Threading.Tasks;
using AmongUs.GameOptions;
using HarmonyLib;
using UnityEngine;

using TownOfHostY.Roles.Core;
using static TownOfHostY.Translator;

namespace TownOfHostY;

[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.CoBegin))]
class SetUpRoleTextCoBeginPatch
{
    public static void Postfix(IntroCutscene __instance, ref Il2CppSystem.Collections.IEnumerator __result)
    {
        var patcher = new CoroutinPatcher(__result);
        patcher.AddPrefix(typeof(IntroCutscene), nameof(IntroCutscene.ShowRole), () => SetUpRoleTextPatch.Apply(__instance));
        __result = patcher.EnumerateWithPatch();
    }
}

class SetUpRoleTextPatch
{
    public static void Apply(IntroCutscene __instance)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        Modules.KnockouterIntro.TryPlay(__instance);
        Modules.TankIntro.TryPlay(__instance);
        Modules.EnforcerIntro.TryPlay(__instance);
        Modules.ZeusIntro.TryPlay(__instance);
        Modules.RiftKillerIntro.TryPlay(__instance);
        Modules.SmasherIntro.TryPlay(__instance);
        Modules.BoomerangIntro.TryPlay(__instance);
        Modules.RocketLauncherIntro.TryPlay(__instance);
        Modules.NineTailedFoxIntro.TryPlay(__instance);
        Modules.KitsuneSpiritIntro.TryPlay(__instance);
        Modules.FriedPotatoIntro.TryPlay(__instance);
        Modules.BlizzardIntro.TryPlay(__instance);
        Modules.ShieldMasterIntro.TryPlay(__instance);
        Modules.DemiageIntro.TryPlay(__instance);
        Modules.BomberIntro.TryPlay(__instance);
        _ = new LateTask(() =>
        {
            // 覚醒前の覚醒役職は、イントロもクルーメイト(?)
            CustomRoles role = Roles.Core.Interfaces.AwakeningRole.ShownRole(PlayerControl.LocalPlayer);

            if (!role.IsVanilla() && true)
            {
                __instance.YouAreText.color = Utils.GetRoleColor(role);
                __instance.RoleText.text = Utils.GetRoleName(role);
                __instance.RoleText.color = Utils.GetRoleColor(role);
                __instance.RoleBlurbText.color = Utils.GetRoleColor(role);
                __instance.RoleBlurbText.text = PlayerControl.LocalPlayer.GetRoleInfo();
            }
            else if (role.IsVanilla())
            {
                __instance.YouAreText.color = Utils.GetRoleColor(role);
                __instance.RoleText.color = Utils.GetRoleColor(role);
                __instance.RoleBlurbText.color = Utils.GetRoleColor(role);
            }

            foreach (var subRole in PlayerState.GetByPlayerId(PlayerControl.LocalPlayer.PlayerId).SubRoles)
            {
                if (subRole == CustomRoles.ChainShifterAddon) continue;
                __instance.RoleBlurbText.text += "\n" + Utils.ColorString(Utils.GetRoleColor(subRole), GetString($"{subRole}Info"));
            }
            __instance.RoleText.text = Roles.Crewmate.SillySheriff.DisguiseText(PlayerControl.LocalPlayer, RoleText.GetRoleNameText(PlayerControl.LocalPlayer.PlayerId, showSubRole: false));

        }, 0.01f, "Override Role Text");
    }
}

[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.CoBegin))]
class CoBeginPatch
{
    public static void Prefix()
    {
        var logger = Logger.Handler("Info");
        logger.Info("------------名前表示------------");
        foreach (var pc in Main.AllPlayerControls)
        {
            logger.Info($"{(pc.AmOwner ? "[*]" : ""),-3}{pc.PlayerId,-2}:{pc.name.PadRightV2(20)}:{pc.cosmetics.nameText.text}({Palette.ColorNames[pc.Data.DefaultOutfit.ColorId].ToString().Replace("Color", "")})");
            pc.cosmetics.nameText.text = pc.name;
        }
        logger.Info("----------役職割り当て----------");
        foreach (var pc in Main.AllPlayerControls)
        {
            logger.Info($"{(pc.AmOwner ? "[*]" : ""),-3}{pc.PlayerId,-2}:{pc?.Data?.PlayerName?.PadRightV2(20)}:{pc.GetAllRoleName().RemoveHtmlTags()}");
        }
        logger.Info("--------------環境--------------");
        foreach (var pc in Main.AllPlayerControls)
        {
            try
            {
                var text = pc.AmOwner ? "[*]" : "   ";
                text += $"{pc.PlayerId,-2}:{pc.Data?.PlayerName?.PadRightV2(20)}:{pc.GetClient()?.PlatformData?.Platform.ToString()?.Replace("Standalone", ""),-11}";
                if (Main.playerVersion.TryGetValue(pc.PlayerId, out PlayerVersion pv))
                    text += $":Mod({pv.forkId}/{pv.version}:{pv.tag})";
                else text += ":Vanilla";
                logger.Info(text);
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, "Platform");
            }
        }
        logger.Info("------------基本設定------------");
        var tmp = GameOptionsManager.Instance.CurrentGameOptions.ToHudString(GameData.Instance ? GameData.Instance.PlayerCount : 10).Split("\r\n").Skip(1);
        foreach (var t in tmp) logger.Info(t);
        logger.Info("------------詳細設定------------");
        foreach (var o in OptionItem.AllOptions)
            if (!o.IsHiddenOn(Options.CurrentGameMode) && (o.Parent == null ? !o.GetString().Equals("0%") : o.Parent.GetBool()))
                logger.Info($"{(o.Parent == null ? o.Name.PadRightV2(40) : $"┗ {o.Name}".PadRightV2(41))}:{o.GetString().RemoveHtmlTags()}");
        logger.Info("-------------その他-------------");
        logger.Info($"プレイヤー数: {Main.AllPlayerControls.Count()}人");

        Main.AllPlayerControls.Do(x => PlayerState.GetByPlayerId(x.PlayerId).InitTask(x));
        GameData.Instance.RecomputeTaskCounts();
        TaskState.InitialTotalTasks = GameData.Instance.TotalTasks;

        GameStates.InGame = true;
    }
}

[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.BeginCrewmate))]
class BeginCrewmatePatch
{
    public static void Prefix(IntroCutscene __instance, ref Il2CppSystem.Collections.Generic.List<PlayerControl> teamToDisplay)
    {
        if (PlayerControl.LocalPlayer.Is(CustomRoleTypes.Neutral)
            || PlayerControl.LocalPlayer.GetCustomRole().IsCCLeaderRoles())
        {
            var soloTeam = new Il2CppSystem.Collections.Generic.List<PlayerControl>();
            soloTeam.Add(PlayerControl.LocalPlayer);
            teamToDisplay = soloTeam;
        }
    }

    public static void Postfix(IntroCutscene __instance, ref Il2CppSystem.Collections.Generic.List<PlayerControl> teamToDisplay)
    {
        CustomRoles role = PlayerControl.LocalPlayer.GetCustomRole();

        if (role.GetRoleInfo()?.IntroSound is AudioClip introSound)
        {
            PlayerControl.LocalPlayer.Data.Role.IntroSound = introSound;
        }

        var pc = PlayerControl.LocalPlayer;
        if (teamToDisplay.Contains(pc) is false) teamToDisplay.Add(pc);

        int numImpostors = Main.NormalOptions.NumImpostors;

        if (!Options.ChangeIntro.GetBool())
        {
            switch (role.GetCustomRoleTypes())
            {
                case CustomRoleTypes.Neutral:
                    __instance.TeamTitle.text = GetString("Neutral");
                    __instance.TeamTitle.color = Color.gray;
                    __instance.ImpostorText.gameObject.SetActive(true);
                    __instance.ImpostorText.text = GetString("NeutralInfo");
                    __instance.BackgroundBar.material.color = Color.gray;
                    StartFadeIntro(__instance, Color.gray, Utils.GetRoleColor(role));
                    break;

                case CustomRoleTypes.Madmate:
                    StartFadeIntro(__instance, Palette.CrewmateBlue, Palette.ImpostorRed);
                    RoleBehaviour impostorRoleMad = null;
                    foreach (var r in RoleManager.Instance.AllRoles)
                    {
                        if (r.Role == RoleTypes.Impostor)
                        {
                            impostorRoleMad = r;
                            break;
                        }
                    }
                    if (impostorRoleMad != null)
                        PlayerControl.LocalPlayer.Data.Role.IntroSound = impostorRoleMad.IntroSound;
                    break;
            }

            switch (role)
            {
                case CustomRoles.FoxSpirit:
                case CustomRoles.Immoralist:
                    __instance.TeamTitle.text = Utils.GetRoleName(CustomRoles.FoxSpirit);
                    __instance.TeamTitle.color = Utils.GetRoleColor(CustomRoles.FoxSpirit);
                    __instance.ImpostorText.gameObject.SetActive(true);
                    __instance.ImpostorText.text = GetString("TeamFoxSpirit");
                    __instance.BackgroundBar.material.color = Utils.GetRoleColor(CustomRoles.FoxSpirit);
                    break;

                case CustomRoles.MadConnecter:
                    __instance.ImpostorText.gameObject.SetActive(true);
                    __instance.ImpostorText.text = numImpostors == 1
                        ? DestroyableSingleton<TranslationController>.Instance.GetString(StringNames.NumImpostorsS)
                        : string.Format(DestroyableSingleton<TranslationController>.Instance.GetString(StringNames.NumImpostorsP), numImpostors);
                    __instance.ImpostorText.text = __instance.ImpostorText.text.Replace("[FF1919FF]", "<color=#FF1919FF>").Replace("[]", "</color>");
                    break;
            }
        }
        else
        {
            switch (role.GetCustomRoleTypes())
            {
                case CustomRoleTypes.Neutral:
                    __instance.TeamTitle.text = Utils.GetRoleName(role);
                    __instance.TeamTitle.color = Utils.GetRoleColor(role);
                    __instance.ImpostorText.gameObject.SetActive(true);
                    __instance.ImpostorText.text = role switch
                    {
                        CustomRoles.Egoist => GetString("TeamEgoist"),
                        CustomRoles.Jackal => GetString("TeamJackal"),
                        CustomRoles.WaveCannonJackal => GetString("TeamJackal"),
                        CustomRoles.JSidekick => GetString("TeamJackal"),
                        CustomRoles.JClient => GetString("TeamJackal"),
                        _ => GetString("NeutralInfo"),
                    };
                    __instance.BackgroundBar.material.color = Utils.GetRoleColor(role);
                    break;

                case CustomRoleTypes.Madmate:
                    __instance.TeamTitle.text = GetString("Madmate");
                    __instance.TeamTitle.color = Utils.GetRoleColor(CustomRoles.Madmate);
                    __instance.ImpostorText.text = GetString("TeamImpostor");
                    StartFadeIntro(__instance, Palette.CrewmateBlue, Palette.ImpostorRed);
                    break;
            }
        }

        switch (role)
        {
            case CustomRoles.Sheriff:
            case CustomRoles.SillySheriff:
            case CustomRoles.MasterSheriff:
                __instance.BackgroundBar.material.color = Palette.CrewmateBlue;
                __instance.ImpostorText.gameObject.SetActive(true);
                __instance.ImpostorText.text = numImpostors == 1
                    ? GetString(StringNames.NumImpostorsS)
                    : string.Format(GetString(StringNames.NumImpostorsP), numImpostors);
                __instance.ImpostorText.text = __instance.ImpostorText.text.Replace("[FF1919FF]", "<color=#FF1919FF>").Replace("[]", "</color>");
                break;

            case CustomRoles.GM:
                __instance.TeamTitle.text = Utils.GetRoleName(role);
                __instance.TeamTitle.color = Utils.GetRoleColor(role);
                __instance.BackgroundBar.material.color = Utils.GetRoleColor(role);
                __instance.ImpostorText.gameObject.SetActive(false);
                break;
        }

        if (Options.IsCCMode)
        {
            if (role.IsCCLeaderRoles())
            {
                __instance.TeamTitle.text = GetString("CCLeaderIntro");
                __instance.TeamTitle.color = Color.red;
                __instance.ImpostorText.gameObject.SetActive(true);
                __instance.ImpostorText.text = GetString("CCLeaderIntro2");
                __instance.BackgroundBar.material.color = Color.red;
                __instance.RoleBlurbText.text = GetString("CCLeaderIntro2");

                RoleBehaviour impostorRole = null;
                foreach (var r in RoleManager.Instance.AllRoles)
                {
                    if (r.Role == RoleTypes.Impostor)
                    {
                        impostorRole = r;
                        break;
                    }
                }
                if (impostorRole != null)
                    PlayerControl.LocalPlayer.Data.Role.IntroSound = impostorRole.IntroSound;
            }
            else
            {
                __instance.TeamTitle.text = GetString("CCNoCatIntro");
                __instance.TeamTitle.color = Utils.GetRoleColor(role);
                __instance.ImpostorText.gameObject.SetActive(true);
                __instance.ImpostorText.text = GetString("CCNoCatIntro2");
                __instance.BackgroundBar.material.color = Color.white;
                __instance.RoleBlurbText.text = GetString("CCNoCatIntro2");

                RoleBehaviour crewmateRole = null;
                foreach (var r in RoleManager.Instance.AllRoles)
                {
                    if (r.Role == RoleTypes.Crewmate)
                    {
                        crewmateRole = r;
                        break;
                    }
                }
                if (crewmateRole != null)
                    PlayerControl.LocalPlayer.Data.Role.IntroSound = crewmateRole.IntroSound;
            }
        }

        if (Input.GetKey(KeyCode.RightShift))
        {
            __instance.TeamTitle.text = Main.ModName;
            __instance.ImpostorText.gameObject.SetActive(true);
            __instance.ImpostorText.text = "https://github.com/botsu221211/TownOfHost_Zero" +
                "\r\nOut Now on Github";
            __instance.TeamTitle.color = Color.cyan;
            StartFadeIntro(__instance, Color.cyan, Color.yellow);
        }
        if (Input.GetKey(KeyCode.RightControl))
        {
            __instance.TeamTitle.text = "Discord Server";
            __instance.ImpostorText.gameObject.SetActive(true);
            __instance.ImpostorText.text = Main.DiscordInviteUrl;
            __instance.TeamTitle.color = Color.magenta;
            StartFadeIntro(__instance, Color.magenta, Color.magenta);
        }
    }

    /// <summary>
    /// イントロの帯の色を 2 秒後から 0.5 秒かけて変える。
    /// (前は await Task.Delay で待っていたが、続きがメインスレッド以外で動き、ゲームの物を触って落ちることがあった。
    ///  LateTask はメインスレッドで動くので安全)
    /// </summary>
    private static void StartFadeIntro(IntroCutscene __instance, Color start, Color end)
    {
        _ = new LateTask(() => FadeIntroStep(__instance, start, end, 0), 2f, "StartFadeIntro");
    }
    private static void FadeIntroStep(IntroCutscene __instance, Color start, Color end, int milliseconds)
    {
        milliseconds += 20;
        if (__instance == null || __instance.BackgroundBar == null || milliseconds > 500) return;
        __instance.BackgroundBar.material.color = Color.Lerp(start, end, milliseconds / 500f);
        _ = new LateTask(() => FadeIntroStep(__instance, start, end, milliseconds), 0.02f, ""); // 名前なし = ログに出さない
    }
}

[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.BeginImpostor))]
class BeginImpostorPatch
{
    public static bool Prefix(IntroCutscene __instance, ref Il2CppSystem.Collections.Generic.List<PlayerControl> yourTeam)
    {
        if (PlayerControl.LocalPlayer.Is(CustomRoles.Sheriff)
            || PlayerControl.LocalPlayer.Is(CustomRoles.SillySheriff)
            || PlayerControl.LocalPlayer.Is(CustomRoles.MasterSheriff))
        {
            yourTeam = new Il2CppSystem.Collections.Generic.List<PlayerControl>();
            yourTeam.Add(PlayerControl.LocalPlayer);
            foreach (var pc in Main.AllPlayerControls)
            {
                if (!pc.AmOwner) yourTeam.Add(pc);
            }
            __instance.BeginCrewmate(yourTeam);
            __instance.overlayHandle.color = Palette.CrewmateBlue;
            return false;
        }

        var localRole = PlayerControl.LocalPlayer.GetCustomRole();
        if (localRole.GetCustomRoleTypes() == CustomRoleTypes.Impostor)
        {
            BeginCrewmatePatch.Prefix(__instance, ref yourTeam);
            if (localRole.GetCustomRoleTypes() == CustomRoleTypes.Impostor)
            {
                foreach (var pc in Main.AllPlayerControls)
                {
                    if (pc.AmOwner || yourTeam.Contains(pc)) continue;
                    if (pc.GetCustomRole().GetCustomRoleTypes() == CustomRoleTypes.Impostor) yourTeam.Add(pc);
                }
            }
            return true;
        }

        BeginCrewmatePatch.Prefix(__instance, ref yourTeam);
        return true;
    }

    public static void Postfix(IntroCutscene __instance, ref Il2CppSystem.Collections.Generic.List<PlayerControl> yourTeam)
    {
        var role = PlayerControl.LocalPlayer.GetCustomRole();
        if (role.GetCustomRoleTypes() != CustomRoleTypes.Impostor)
        {
            BeginCrewmatePatch.Postfix(__instance, ref yourTeam);
        }
    }
}

[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.OnDestroy))]
class IntroCutsceneDestroyPatch
{
    public static void Postfix(IntroCutscene __instance)
    {
        if (!GameStates.IsInGame) return;

        Main.introDestroyed = true;
        var mapId = Main.NormalOptions.MapId;

        if (AmongUsClient.Instance.AmHost)
        {
            if (mapId != 4)
            {
                Main.AllPlayerControls.Do(pc => pc.RpcResetAbilityCooldown());
                if (Options.FixFirstKillCooldown.GetBool())
                {
                    _ = new LateTask(() =>
                    {
                        Main.AllPlayerControls.Do(pc => pc.SetKillCooldown(Main.AllPlayerKillCooldown[pc.PlayerId] - 2f));
                    }, 2f, "FixKillCooldownTask");
                }
            }

            if (PlayerControl.LocalPlayer.Is(CustomRoles.GM))
            {
                PlayerControl.LocalPlayer.RpcExile();
                PlayerState.GetByPlayerId(PlayerControl.LocalPlayer.PlayerId).SetDead();
            }

            switch ((MapNames)mapId)
            {
                case MapNames.Skeld:
                    if (Options.RandomSpawn_Skeld.GetBool() && !Options.FirstFixedSpawn_Skeld.GetBool())
                        Main.AllPlayerControls.Do(new RandomSpawn.SkeldSpawnMap().RandomTeleport);
                    break;
                case MapNames.MiraHQ:
                    if (Options.RandomSpawn_MiraHQ.GetBool() && !Options.FirstFixedSpawn_MiraHQ.GetBool())
                        Main.AllPlayerControls.Do(new RandomSpawn.MiraHQSpawnMap().RandomTeleport);
                    break;
                case MapNames.Polus:
                    if (Options.RandomSpawn_Polus.GetBool() && !Options.FirstFixedSpawn_Polus.GetBool())
                        Main.AllPlayerControls.Do(new RandomSpawn.PolusSpawnMap().RandomTeleport);
                    break;
                case MapNames.Fungle:
                    if (Options.RandomSpawn_Fungle.GetBool() && !Options.FirstFixedSpawn_Fungle.GetBool())
                        Main.AllPlayerControls.Do(new RandomSpawn.FungleSpawnMap().RandomTeleport);
                    break;
            }

            var roleInfo = PlayerControl.LocalPlayer.GetCustomRole().GetRoleInfo();
            var amDesyncImpostor = roleInfo?.IsDesyncImpostor == true;
            if (amDesyncImpostor)
            {
                PlayerControl.LocalPlayer.Data.Role.AffectedByLightAffectors = false;
            }

            foreach (var kvp in PlayerState.AllPlayerStates)
            {
                kvp.Value.IsBlackOut = false;
            }
            // 暗転を解除しただけでは各プレイヤーに設定が送られず、視界 0 のまま始まることがあるので送り直す
            Utils.MarkEveryoneDirtySettings();
            // 人狼モード: すぐに最初の会議
            Modules.WerewolfMode.OnIntroDestroyed();
            Modules.BrawlMode.OnIntroDestroyed();

            _ = new LateTask(() =>
            {
                Utils.NotifyRoles(ForceLoop: true);
                Utils.MarkEveryoneDirtySettings();
            }, 1.25f, "NotifyRoles");
        }
        else
        {
            var roleInfo = PlayerControl.LocalPlayer.GetCustomRole().GetRoleInfo();
            var amDesyncImpostor = roleInfo?.IsDesyncImpostor == true;
            if (amDesyncImpostor)
            {
                PlayerControl.LocalPlayer.Data.Role.AffectedByLightAffectors = false;
            }
        }

        Logger.Info("OnDestroy", "IntroCutscene");
    }
}
