using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using Hazel;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

using TownOfHostZero.Attributes;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Neutral;
using static TownOfHostZero.Translator;

namespace TownOfHostZero;



[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CoStartGame))]
class ChangeRoleSettings
{
    public static void Postfix(AmongUsClient __instance)
    {
        try
        {
            Logger.Info("CoStartGame invoked: starting game initialization", "ChangeRoleSettings");
            Modules.ReadyCheck.OnGameStart();
            Modules.LobbyTag.OnGameStart();
            Modules.LobbyVote.Reset();

            if (GameOptionsManager.Instance == null)
            {
                Logger.Error("CRITICAL: GameOptionsManager.Instance が null です", "ChangeRoleSettings");
                AmongUsClient.Instance.ExitGame(DisconnectReasons.ExitGame);
                return;
            }

            if (GameOptionsManager.Instance.CurrentGameOptions == null)
            {
                Logger.Error("CRITICAL: CurrentGameOptions が null です", "ChangeRoleSettings");
                AmongUsClient.Instance.ExitGame(DisconnectReasons.ExitGame);
                return;
            }

            Logger.Info($"GameOptions 初期化確認: OK", "ChangeRoleSettings");
            Logger.Info($"NormalOptions: {GameOptionsManager.Instance.currentNormalGameOptions != null}", "ChangeRoleSettings");

            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Shapeshifter, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Phantom, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Engineer, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Scientist, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Tracker, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Noisemaker, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.GuardianAngel, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Viper, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Detective, 0, 0);
            Main.NormalOptions.roleOptions.SetRoleRate(RoleTypes.Judge, 0, 0);

            if (Options.IsCCMode) Main.NormalOptions.NumImpostors = 1;

            Main.AllPlayerKillCooldown = new Dictionary<byte, float>();
            Main.AllPlayerSpeed = new Dictionary<byte, float>();

            Main.SKMadmateNowCount = 0;

            Main.AfterMeetingDeathPlayers = new();
            Main.clientIdList = new();

            Main.CheckShapeshift = new();
            Main.ShapeshiftTarget = new();

            Main.ShowRoleInfoAtMeeting = new();

            ReportDeadBodyPatch.CannotReportList = new();
            ReportDeadBodyPatch.CannotReportByDeadBodyList = new();
            ReportDeadBodyPatch.KeepHostButtons = -1;
            ReportDeadBodyPatch.DontReportMarkList = new();
            MeetingHudPatch.RevengeTargetPlayer = new();
            Options.UsedButtonCount = 0;

            Main.RealOptionsData = new OptionBackupData(GameOptionsManager.Instance.CurrentGameOptions);

            if (Main.RealOptionsData == null)
            {
                Logger.Error("CRITICAL: RealOptionsData の初期化に失敗しました", "ChangeRoleSettings");
                AmongUsClient.Instance.ExitGame(DisconnectReasons.ExitGame);
                return;
            }

            Logger.Info($"RealOptionsData 初期化: OK", "ChangeRoleSettings");
            Logger.Info($"RealOptionsData.NumLongTasks: {Main.RealOptionsData.GetInt(Int32OptionNames.NumLongTasks)}", "ChangeRoleSettings");
            Logger.Info($"RealOptionsData.NumShortTasks: {Main.RealOptionsData.GetInt(Int32OptionNames.NumShortTasks)}", "ChangeRoleSettings");

            Main.introDestroyed = false;
            Main.IsSetRoleFinished = false;

            HudManagerCoShowIntroPatch.Cancel = true;


            SelectRolesPatch.roleAssigned = false;
            RpcSetTasksPatch.taskIds.Clear();

            if (Options.CurrentGameMode == CustomGameMode.Standard)
            {
                _ = new LateTask(() =>
                {
                    GameDataSerializePatch.SerializeMessageCount++;
                    bool IsSend = false;
                    var stream = MessageWriter.Get(SendOption.Reliable);
                    stream.StartMessage(5);
                    stream.Write(AmongUsClient.Instance.GameId);
                    foreach (var data in GameData.Instance.AllPlayers)
                    {
                        if (data.PlayerId == 0) continue;
                        if (IsSend)
                        {
                            stream = MessageWriter.Get(SendOption.Reliable);
                            stream.StartMessage(5);
                            stream.Write(AmongUsClient.Instance.GameId);
                            IsSend = false;
                        }
                        data.Disconnected = true;
                        stream.StartMessage(1);
                        stream.WritePacked(data.NetId);
                        data.Serialize(stream, false);
                        stream.EndMessage();
                        if (stream.Length > 800)
                        {
                            IsSend = true;
                            stream.EndMessage();
                            AmongUsClient.Instance.SendOrDisconnect(stream);
                            stream.Recycle();
                        }
                    }
                    if (!IsSend)
                    {
                        stream.EndMessage();
                        AmongUsClient.Instance.SendOrDisconnect(stream);
                        stream.Recycle();
                    }
                    GameDataSerializePatch.SerializeMessageCount--;

                    GameDataSerializePatch.DontTouch = true;
                    foreach (var data in GameData.Instance.AllPlayers)
                        data.Disconnected = false;
                }, 0.5f, "CoGameIntroWeight");
            }

            RandomSpawn.CustomNetworkTransformPatch.FirstTP = new();

            Main.DefaultCrewmateVision = Main.RealOptionsData.GetFloat(FloatOptionNames.CrewLightMod);
            Main.DefaultImpostorVision = Main.RealOptionsData.GetFloat(FloatOptionNames.ImpostorLightMod);

            Main.LastNotifyNames = new();
            Main.PlayerColors = new();
            Main.AllPlayerNames = new();

            var invalidColor = Main.AllPlayerControls.Where(p => p.Data.DefaultOutfit.ColorId < 0 || Palette.PlayerColors.Length <= p.Data.DefaultOutfit.ColorId);
            if (invalidColor.Any())
            {
                var msg = Translator.GetString("Error.InvalidColor");
                Logger.SendInGame(msg);
                msg += "\n" + string.Join(",", invalidColor.Select(p => $"{p.name}({p.Data.DefaultOutfit.ColorId})"));
                Utils.SendMessageAutoSplit(msg, true);
                Logger.Error(msg, "CoStartGame");
            }

            GameModuleInitializerAttribute.InitializeAll();

            foreach (var target in Main.AllPlayerControls)
            {
                foreach (var seer in Main.AllPlayerControls)
                {
                    var pair = (target.PlayerId, seer.PlayerId);
                    Main.LastNotifyNames[pair] = target.name;
                }
            }

            foreach (var pc in Main.AllPlayerControls)
            {
                var colorId = pc.Data.DefaultOutfit.ColorId;
                if (AmongUsClient.Instance.AmHost)
                {
                    if (Options.GetNameChangeModes() == NameChange.Color)
                    {
                        pc.RpcSetName(Palette.GetColorName(colorId));
                    }
                }
                PlayerState.Create(pc.PlayerId);
                if (!Main.AllPlayerNames.ContainsKey(pc.PlayerId))
                    Main.AllPlayerNames[pc.PlayerId] = pc?.Data?.PlayerName;
                Main.PlayerColors[pc.PlayerId] = Palette.PlayerColors[colorId];
                Main.AllPlayerSpeed[pc.PlayerId] = Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod);
                ReportDeadBodyPatch.WaitReport[pc.PlayerId] = new();
                pc.cosmetics.nameText.text = pc.name;

                RandomSpawn.CustomNetworkTransformPatch.FirstTP.Add(pc.PlayerId, true);
                var outfit = pc.Data.DefaultOutfit;
                Camouflage.PlayerSkins[pc.PlayerId] = new NetworkedPlayerInfo.PlayerOutfit().Set(outfit.PlayerName, outfit.ColorId, outfit.HatId, outfit.SkinId, outfit.VisorId, outfit.PetId, outfit.NamePlateId);
                Main.clientIdList.Add(pc.GetClientId());

                if (Options.ShowRoleInfoAtFirstMeeting.GetBool())
                {
                    Main.ShowRoleInfoAtMeeting.Add(pc.PlayerId);
                }
            }

            Main.VisibleTasksCount = true;
            Patches.GMAutoPossessPatch.ResetForNewGame();
            if (__instance.AmHost)
            {
                if (Options.CurrentGameMode == CustomGameMode.HideAndSeek)
                {
                    Options.HideAndSeekKillDelayTimer = Options.KillDelay.GetFloat();
                }
                if (Options.IsStandardHAS)
                {
                    Options.HideAndSeekKillDelayTimer = Options.StandardHASWaitingTime.GetFloat();
                }
            }

            IRandom.SetInstanceById(Options.RoleAssigningAlgorithm.GetValue());

            MeetingStates.FirstMeeting = true;
            GameStates.AlreadyDied = false;

            Logger.Info("ChangeRoleSettings 完了", "ChangeRoleSettings");
        }
        catch (System.Exception ex)
        {
            Logger.Error($"ChangeRoleSettings で例外が発生しました: {ex.Message}", "ChangeRoleSettings");
            Logger.Exception(ex, "ChangeRoleSettings");
            AmongUsClient.Instance.ExitGame(DisconnectReasons.ExitGame);
        }
    }
}

[HarmonyPatch(typeof(RoleManager), nameof(RoleManager.SelectRoles))]
class SelectRolesPatch
{

    public static List<byte> Disconnected = new();

    public static bool roleAssigned = false;


    public static bool Prefix()
    {
        if (!AmongUsClient.Instance.AmHost) return true;

        if (Options.CurrentGameMode != CustomGameMode.Standard) return true;


        Dictionary<byte, CustomRpcSender> senders = new();
        foreach (var pc in Main.AllPlayerControls)
        {
            senders[pc.PlayerId] = new CustomRpcSender($"{pc.name}'s SetRole Sender", SendOption.None, false)
                .StartMessage(pc.GetClientId());
        }
        RpcSetRoleReplacer.StartReplace(senders);

        RoleAssignManager.SelectAssignRoles();

        var assignRoleList = RoleAssignManager.GetAssignRoleList();
        SelectRoles.AddToAssignRoleList(assignRoleList);
        Modules.BrawlMode.OverrideAssignRoles(assignRoleList); // 大乱闘モード: 役職の欄の役職と、残りは乱闘者
        List<PlayerControl> UnassignedPlayers = new(Main.AllPlayerControls);
        if (Options.EnableGM.GetBool()) UnassignedPlayers.Remove(PlayerControl.LocalPlayer); // GM のホストに役職を配ると、コンビ役の片方などが消える
        var rand = IRandom.Instance;


        foreach (var customRole in assignRoleList)
        {
            if (UnassignedPlayers.Count == 0) break;

            if (customRole > CustomRoles.StartAddon) continue;

            var roleInfo = CustomRoleManager.GetRoleInfo(customRole);
            if (roleInfo != null && roleInfo.IsDesyncImpostor) continue;

            var selectedPlayer = SelectRoles.TakePlayer(customRole, UnassignedPlayers)
                ?? NoRepeatRole.Pick(customRole, UnassignedPlayers, rand);
            UnassignedPlayers.Remove(selectedPlayer);

            PlayerState.GetByPlayerId(selectedPlayer.PlayerId).SetMainRole(customRole, true);
            Logger.Info($"役職設定(pre-assign): {selectedPlayer?.Data?.PlayerName} = {customRole}", "AssignRoles");
        }


        List<PlayerControl> AllPlayers = new();
        foreach (var pc in Main.AllPlayerControls)
        {
            var state = PlayerState.GetByPlayerId(pc.PlayerId);
            if (state != null && state.GetNowMainRole() != CustomRoles.NotAssigned)
                continue;
            AllPlayers.Add(pc);
        }

        // GM割り当て
        if (Options.EnableGM.GetBool())
        {
            AllPlayers.RemoveAll(x => x == PlayerControl.LocalPlayer);
            PlayerControl.LocalPlayer.RpcSetRole(RoleTypes.Crewmate);
            PlayerState.GetByPlayerId(PlayerControl.LocalPlayer.PlayerId).SetMainRole(CustomRoles.GM);
            PlayerControl.LocalPlayer.Data.IsDead = true;
        }


        Dictionary<(byte, byte), RoleTypes> rolesMap = new();

        foreach (var customRole in assignRoleList)
        {
            var roleInfo = CustomRoleManager.GetRoleInfo(customRole);
            if (roleInfo == null || !roleInfo.IsDesyncImpostor) continue;
            if (AllPlayers.Count == 0) break;

            var player = SelectRoles.TakePlayer(customRole, AllPlayers)
                ?? NoRepeatRole.Pick(customRole, AllPlayers, rand);
            AllPlayers.Remove(player);
            PlayerState.GetByPlayerId(player.PlayerId).SetMainRole(customRole);
            Logger.Info($"役職設定(desync): {player?.Data?.PlayerName} = {customRole}", "AssignRoles");

            var hostId = PlayerControl.LocalPlayer.PlayerId;
            var selfRole = player.PlayerId == hostId ? RoleTypes.Crewmate : roleInfo.BaseRoleType.Invoke();
            var othersRole = player.PlayerId == hostId ? RoleTypes.Crewmate : RoleTypes.Scientist;

            foreach (var target in Main.AllPlayerControls)
                rolesMap[(player.PlayerId, target.PlayerId)] =
                    (player.PlayerId == target.PlayerId) ? selfRole : othersRole;

            foreach (var seer in Main.AllPlayerControls)
                if (player.PlayerId != seer.PlayerId)
                    rolesMap[(seer.PlayerId, player.PlayerId)] = othersRole;

            RpcSetRoleReplacer.OverriddenSenderList.Add(senders[player.PlayerId]);
            player.StartCoroutine(player.CoSetRole(othersRole, false));
            player.Data.IsDead = true;
        }

        {
            Il2CppSystem.Collections.Generic.List<NetworkedPlayerInfo> playerInfos = new();
            foreach (NetworkedPlayerInfo data in GameData.Instance.AllPlayers)
            {
                if (data.Object != null && !data.IsDead && !Disconnected.Contains(data.PlayerId))
                {
                    var state = PlayerState.GetByPlayerId(data.PlayerId);
                    if (state != null && state.GetNowMainRole() != CustomRoles.NotAssigned)
                        continue;
                    playerInfos.Add(data);
                }
            }

            if (playerInfos.Count > 0)
            {
                IGameOptions currentGameOptions = GameOptionsManager.Instance.CurrentGameOptions;
                int adjustedNumImpostors = GameOptionsManager.Instance.CurrentGameOptions.GetAdjustedNumImpostors(playerInfos.Count);


                int alreadyAssignedImpostors = Main.AllPlayerControls.Count(pc =>
                {
                    var role = PlayerState.GetByPlayerId(pc.PlayerId)?.GetNowMainRole() ?? CustomRoles.NotAssigned;
                    return role != CustomRoles.NotAssigned && role.IsImpostor();
                });
                adjustedNumImpostors = Math.Max(0, adjustedNumImpostors - alreadyAssignedImpostors);

                Logger.Info($"NomalAssign playerInfos: {playerInfos.Count}, impostor: {adjustedNumImpostors}", "AssignRoles");

                GameManager.Instance.LogicRoleSelection.AssignRolesForTeam(
                    playerInfos, currentGameOptions, RoleTeamTypes.Impostor,
                    adjustedNumImpostors, new Il2CppSystem.Nullable<RoleTypes>(RoleTypes.Impostor));
                GameManager.Instance.LogicRoleSelection.AssignRolesForTeam(
                    playerInfos, currentGameOptions, RoleTeamTypes.Crewmate,
                    int.MaxValue, new Il2CppSystem.Nullable<RoleTypes>(RoleTypes.Crewmate));
            }
            else
            {
                Logger.Info("NomalAssign playerInfos: 0 → スキップ", "AssignRoles");
            }
        }

        SelectRoles.Clear();
        AssignCustomRolesPostProcess(senders);
        // 次の試合で同じ役職を避けるために覚えておく
        NoRepeatRole.Record();
        // 陣営の希望(/hp)は 1 試合だけ
        TeamHope.OnRolesAssigned();

        return false;
    }


    private static void AssignCustomRolesPostProcess(Dictionary<byte, CustomRpcSender> senders)
    {
        if (!AmongUsClient.Instance.AmHost) return;


        List<PlayerControl> Crewmates = new();
        List<PlayerControl> Impostors = new();
        List<PlayerControl> Scientists = new();
        List<PlayerControl> Engineers = new();
        List<PlayerControl> Trackers = new();
        List<PlayerControl> Noisemakers = new();
        List<PlayerControl> Detectives = new();
        List<PlayerControl> Judges = new();
        List<PlayerControl> GuardianAngels = new();
        List<PlayerControl> Shapeshifters = new();
        List<PlayerControl> Phantoms = new();
        List<PlayerControl> Vipers = new();


        var storedRoles = new System.Collections.Generic.Dictionary<byte, RoleTypes>();
        if (RpcSetRoleReplacer.StoragedData != null)
        {
            foreach (var pair in RpcSetRoleReplacer.StoragedData)
                storedRoles[pair.Item1.PlayerId] = pair.Item2;
        }

        foreach (var pc in Main.AllPlayerControls)
        {
            pc.Data.IsDead = false;
            var state = PlayerState.GetByPlayerId(pc.PlayerId);
            if (state.GetNowMainRole() != CustomRoles.NotAssigned) continue;

            var assignedRoleType = storedRoles.TryGetValue(pc.PlayerId, out var rt) ? rt : pc.Data.Role.Role;

            var role = CustomRoles.NotAssigned;
            switch (assignedRoleType)
            {
                case RoleTypes.Crewmate: Crewmates.Add(pc); role = CustomRoles.Crewmate; break;
                case RoleTypes.Impostor: Impostors.Add(pc); role = CustomRoles.Impostor; break;
                case RoleTypes.Scientist: Scientists.Add(pc); role = CustomRoles.Scientist; break;
                case RoleTypes.Engineer: Engineers.Add(pc); role = CustomRoles.Engineer; break;
                case RoleTypes.Tracker: Trackers.Add(pc); role = CustomRoles.Tracker; break;
                case RoleTypes.Noisemaker: Noisemakers.Add(pc); role = CustomRoles.Noisemaker; break;
                case RoleTypes.Detective: Detectives.Add(pc); role = CustomRoles.Detective; break;
                case RoleTypes.Judge: Judges.Add(pc); role = CustomRoles.Judge; break;
                case RoleTypes.GuardianAngel: GuardianAngels.Add(pc); role = CustomRoles.GuardianAngel; break;
                case RoleTypes.Shapeshifter: Shapeshifters.Add(pc); role = CustomRoles.Shapeshifter; break;
                case RoleTypes.Phantom: Phantoms.Add(pc); role = CustomRoles.Phantom; break;
                case RoleTypes.Viper: Vipers.Add(pc); role = CustomRoles.Viper; break;
                default:
                    Logger.SendInGame(string.Format(GetString("Error.InvalidRoleAssignment"), pc?.Data?.PlayerName));
                    break;
            }
            if (role != CustomRoles.NotAssigned)
                state.SetMainRole(role);
        }


        RpcSetRoleReplacer.Release();
        senders?.Do(kvp =>
        {
            var s = kvp.Value;
            if (s.CurrentState == CustomRpcSender.State.Ready)
                s.SendMessage();
            else
                s.stream.Recycle();
        });

        RpcSetRoleReplacer.senders = null;
        RpcSetRoleReplacer.OverriddenSenderList = null;
        RpcSetRoleReplacer.StoragedData = null;
        roleAssigned = false;
        Disconnected.Clear();


        foreach (var role in CustomRolesHelper.AllStandardRoles)
        {
            if (role.IsVanilla()) continue;

            var specificList = role.GetRoleTypes() switch
            {
                RoleTypes.Impostor => Impostors,
                RoleTypes.Shapeshifter => Shapeshifters,
                RoleTypes.Phantom => Phantoms,
                RoleTypes.Viper => Vipers,
                RoleTypes.Scientist => Scientists,
                RoleTypes.Engineer => Engineers,
                RoleTypes.Tracker => Trackers,
                RoleTypes.Noisemaker => Noisemakers,
                RoleTypes.Detective => Detectives,
                RoleTypes.Judge => Judges,
                RoleTypes.GuardianAngel => GuardianAngels,
                _ => Crewmates,
            };
            var baseRoleList = specificList.Count > 0 ? specificList
                : (role.GetCustomRoleTypes() == CustomRoleTypes.Impostor ? Impostors : Crewmates);
            AssignCustomRolesFromList(role, baseRoleList);
        }

        // Random-Addon
        List<PlayerControl> allPlayersbySub = new();
        foreach (var pc in Main.AllPlayerControls)
        {
            if (!pc.Is(CustomRoles.GM)) allPlayersbySub.Add(pc);
        }
        if (!CustomRoles.PlatonicLover.IsEnable() && CustomRoles.Lovers.IsEnable())
            AssignCustomSubRolesFromList(CustomRoles.Lovers, allPlayersbySub, 2);
        foreach (var role in new CustomRoles[] {
            CustomRoles.AddWatch, CustomRoles.Sunglasses, CustomRoles.AddLight,
            CustomRoles.AddSeer, CustomRoles.Autopsy,
            CustomRoles.Clumsy, CustomRoles.Revenger, CustomRoles.Management,
            CustomRoles.InfoPoor, CustomRoles.Sending, CustomRoles.TieBreaker,
            CustomRoles.NonReport, CustomRoles.PlusVote, CustomRoles.Guarding,
            CustomRoles.AddBait, CustomRoles.Refusing, CustomRoles.Revealer, CustomRoles.Infinity,
            CustomRoles.Explode })
        {
            AssignCustomSubRolesDuplicatable(role, allPlayersbySub);
        }

        Modules.BrawlMode.StripAddons(); // 大乱闘モード: 属性は付けない
        foreach (var pair in PlayerState.AllPlayerStates)
        {
            ExtendedPlayerControl.RpcSetCustomRole(pair.Key, pair.Value.GetNowMainRole());
            foreach (var subRole in pair.Value.SubRoles)
                ExtendedPlayerControl.RpcSetCustomRole(pair.Key, subRole);
        }

        CustomRoleManager.CreateInstance();
        // 役職図鑑に登録(初めての役職は最初の会議で本人に知らせる)
        Modules.RoleCollection.OnRolesAssigned();
        Modules.PlayerStats.OnRolesAssigned();
        // 期間限定(クリスマス): クリスマス役職がいれば最初の会議で通知
        Modules.Christmas.OnRolesAssigned();
        foreach (var pc in Main.AllPlayerControls)
        {
            HudManager.Instance.SetHudActive(true);
            pc.ResetKillCooldown();

            // DirectAssign-Addon
            // 付加役職の直接割り当て設定を持たない役職(MadUnknown など)は飛ばす
            if (pc.GetCustomRole().IsAddAddOn()
                && ((Options.AddOnBuffAssign.TryGetValue(pc.GetCustomRole(), out var buffOpt) && buffOpt.GetBool())
                    || (Options.AddOnDebuffAssign.TryGetValue(pc.GetCustomRole(), out var debuffOpt) && debuffOpt.GetBool())))
            {
                foreach (var Addon in CustomRolesHelper.AllAddOnRoles)
                {
                    if (Options.AddOnRoleOptions.TryGetValue((pc.GetCustomRole(), Addon), out var option) && option.GetBool())
                        pc.RpcSetCustomRole(Addon);
                }
            }

            // 通常モードでかくれんぼをする人用
            if (Options.IsStandardHAS)
            {
                foreach (var seer in Main.AllPlayerControls)
                {
                    if (seer == pc) continue;
                    if (pc.GetCustomRole().IsImpostor() || pc.IsNeutralKiller())
                        NameColorManager.Add(seer.PlayerId, pc.PlayerId);
                }
            }
            foreach (var seer in Main.AllPlayerControls)
            {
                if (seer == pc) continue;
                if (pc.Is(CustomRoles.GM)
                    || (pc.Is(CustomRoles.Workaholic) && Workaholic.Seen))
                    NameColorManager.Add(seer.PlayerId, pc.PlayerId, pc.GetRoleColorCode());
            }
        }

        GameEndChecker.SetPredicateToNormal();
        SkinChangeMode.ChangeSkin();

        GameOptionsSender.AllSenders.Clear();
        foreach (var pc in Main.AllPlayerControls)
        {
            if (!pc.AmOwner)
                GameOptionsSender.AllSenders.Add(new PlayerGameOptionsSender(pc));
        }
        foreach (var pc in Main.AllPlayerControls)
        {
            if (pc.AmOwner)
                GameOptionsSender.AllSenders.Add(new PlayerGameOptionsSender(pc));
        }

        Utils.CountAlivePlayers(true);
        Utils.SyncAllSettings();
        SetColorPatch.IsAntiGlitchDisabled = false;


        if (Options.CurrentGameMode == CustomGameMode.Standard)
            StandardIntroHelper.ShowIntroForVanilla();
    }


    private static void AssignDesyncRole(
        CustomRoles role,
        List<PlayerControl> AllPlayers,
        Dictionary<byte, CustomRpcSender> senders,
        Dictionary<(byte, byte), RoleTypes> rolesMap,
        RoleTypes BaseRole,
        RoleTypes hostBaseRole = RoleTypes.Crewmate)
    {
        if (!role.IsPresent()) return;

        var hostId = PlayerControl.LocalPlayer.PlayerId;
        var rand = IRandom.Instance;

        for (var i = 0; i < role.GetRealCount(); i++)
        {
            if (AllPlayers.Count <= 0) break;
            var player = AllPlayers[rand.Next(0, AllPlayers.Count)];
            AllPlayers.Remove(player);
            PlayerState.GetByPlayerId(player.PlayerId).SetMainRole(role);
            Logger.Info("役職設定(desync):" + player?.Data?.PlayerName + " = " + role.ToString(), "AssignRoles");

            var selfRole = player.PlayerId == hostId ? hostBaseRole : BaseRole;
            var othersRole = player.PlayerId == hostId ? RoleTypes.Crewmate : RoleTypes.Scientist;

            foreach (var target in Main.AllPlayerControls)
                rolesMap[(player.PlayerId, target.PlayerId)] =
                    (player.PlayerId == target.PlayerId) ? selfRole : othersRole;

            foreach (var seer in Main.AllPlayerControls)
                if (player.PlayerId != seer.PlayerId)
                    rolesMap[(seer.PlayerId, player.PlayerId)] = othersRole;

            RpcSetRoleReplacer.OverriddenSenderList.Add(senders[player.PlayerId]);
            player.StartCoroutine(player.CoSetRole(othersRole, false));
            player.Data.IsDead = true;
        }
    }


    public static bool AssignDesyncRole(CustomRoles role, List<PlayerControl> AllPlayers, ref int assignedNum, RoleTypes BaseRole, RoleTypes hostBaseRole = RoleTypes.Crewmate)
    {
        assignedNum = 0;
        if (!role.IsPresent()) return false;

        var hostId = PlayerControl.LocalPlayer.PlayerId;
        var rand = IRandom.Instance;

        for (var i = 0; i < role.GetRealCount(); i++)
        {
            if (AllPlayers.Count <= 0) break;
            var player = AllPlayers[rand.Next(0, AllPlayers.Count)];
            AllPlayers.Remove(player);
            PlayerState.GetByPlayerId(player.PlayerId).SetMainRole(role);
            Logger.Info("役職設定(desync):" + player?.Data?.PlayerName + " = " + role.ToString(), "AssignRoles");

            var selfRole = player.PlayerId == hostId ? hostBaseRole : BaseRole;
            var othersRole = player.PlayerId == hostId ? RoleTypes.Crewmate : RoleTypes.Scientist;

            if (player.PlayerId == hostId)
                RpcSetRoleReplacer.RpcSetRoleDirect(player, selfRole, player);
            else
                player.StartCoroutine(player.CoSetRole(othersRole, false));

            player.Data.IsDead = true;
            assignedNum++;
        }
        return assignedNum > 0;
    }


    public static void AssignRolesNormal(Dictionary<RoleTypes, int> roleTypesList, int assignedNumImpostors)
    {
        Il2CppSystem.Collections.Generic.List<NetworkedPlayerInfo> playerInfos = new();
        foreach (NetworkedPlayerInfo data in GameData.Instance.AllPlayers)
        {
            if (data.Object != null && !data.IsDead && !Disconnected.Contains(data.PlayerId))
                playerInfos.Add(data);
        }

        IGameOptions currentGameOptions = GameOptionsManager.Instance.CurrentGameOptions;
        int adjustedNumImpostors = GameOptionsManager.Instance.CurrentGameOptions.GetAdjustedNumImpostors(playerInfos.Count);
        adjustedNumImpostors = Math.Max(0, adjustedNumImpostors - assignedNumImpostors);

        Logger.Info($"AssignRolesNormal playerInfos: {playerInfos.Count}, impostor: {adjustedNumImpostors}", "AssignRoles");

        GameManager.Instance.LogicRoleSelection.AssignRolesForTeam(
            playerInfos, currentGameOptions, RoleTeamTypes.Impostor,
            adjustedNumImpostors, new Il2CppSystem.Nullable<RoleTypes>(RoleTypes.Impostor));
        GameManager.Instance.LogicRoleSelection.AssignRolesForTeam(
            playerInfos, currentGameOptions, RoleTeamTypes.Crewmate,
            int.MaxValue, new Il2CppSystem.Nullable<RoleTypes>(RoleTypes.Crewmate));
    }


    public static Dictionary<RoleTypes, List<PlayerControl>> GetRoleTypePlayers()
    {
        Dictionary<RoleTypes, List<PlayerControl>> roleTypePlayers = new();
        foreach (var roleType in new RoleTypes[] {
            RoleTypes.Crewmate, RoleTypes.Scientist, RoleTypes.Engineer,
            RoleTypes.Tracker, RoleTypes.Noisemaker, RoleTypes.GuardianAngel,
            RoleTypes.Impostor, RoleTypes.Shapeshifter, RoleTypes.Phantom,
            RoleTypes.Viper, RoleTypes.Detective, RoleTypes.Judge })
        {
            roleTypePlayers.Add(roleType, new());
        }

        foreach (var pc in Main.AllPlayerControls)
        {
            pc.Data.IsDead = false;
            var state = PlayerState.GetByPlayerId(pc.PlayerId);
            if (state.GetNowMainRole() != CustomRoles.NotAssigned) continue;

            var roleType = pc.Data.Role.Role;
            if (!roleTypePlayers.TryGetValue(roleType, out var list))
            {
                Logger.SendInGame(string.Format(GetString("Error.InvalidRoleAssignment"), pc?.Data?.PlayerName));
                continue;
            }
            list.Add(pc);

            var defaultRole = roleType switch
            {
                RoleTypes.Crewmate => CustomRoles.Crewmate,
                RoleTypes.Scientist => CustomRoles.Scientist,
                RoleTypes.Engineer => CustomRoles.Engineer,
                RoleTypes.Tracker => CustomRoles.Tracker,
                RoleTypes.Noisemaker => CustomRoles.Noisemaker,
                RoleTypes.GuardianAngel => CustomRoles.GuardianAngel,
                RoleTypes.Impostor => CustomRoles.Impostor,
                RoleTypes.Shapeshifter => CustomRoles.Shapeshifter,
                RoleTypes.Phantom => CustomRoles.Phantom,
                RoleTypes.Viper => CustomRoles.Viper,
                RoleTypes.Detective => CustomRoles.Detective,
                RoleTypes.Judge => CustomRoles.Judge,
                _ => CustomRoles.NotAssigned,
            };
            if (defaultRole != CustomRoles.NotAssigned)
                state.SetMainRole(defaultRole);
        }

        return roleTypePlayers;
    }

    public static List<PlayerControl> AssignCustomRolesFromList(CustomRoles role, List<PlayerControl> players, int RawCount = -1)
    {
        if (players == null || players.Count <= 0) return null;
        var rand = IRandom.Instance;
        var count = Math.Clamp(RawCount, 0, players.Count);
        if (RawCount == -1)
        {
            var alreadyAssigned = Main.AllPlayerControls.Count(pc => pc.Is(role));
            count = Math.Clamp(role.GetRealCount() - alreadyAssigned, 0, players.Count);
        }
        if (count <= 0) return null;
        List<PlayerControl> AssignedPlayers = new();
        SetColorPatch.IsAntiGlitchDisabled = true;
        for (var i = 0; i < count; i++)
        {
            var player = NoRepeatRole.Pick(role, players, rand);
            AssignedPlayers.Add(player);
            players.Remove(player);
            PlayerState.GetByPlayerId(player.PlayerId).SetMainRole(role, true);
            Logger.Info("役職設定:" + player?.Data?.PlayerName + " = " + role.ToString(), "AssignRoles");

            if (Options.CurrentGameMode == CustomGameMode.HideAndSeek)
            {
                if (player.Is(CustomRoles.HASTroll))
                    player.RpcSetColor(2);
                else if (player.Is(CustomRoles.HASFox))
                    player.RpcSetColor(3);
            }
        }
        SetColorPatch.IsAntiGlitchDisabled = false;
        return AssignedPlayers;
    }


    private static void AssignCustomSubRolesDuplicatable(CustomRoles role, List<PlayerControl> allPlayersbySub)
    {
        if (allPlayersbySub == null || allPlayersbySub.Count <= 0) return;
        var count = role.GetCount();
        if (count <= 0) return;
        var chance = role.GetChance();
        if (chance <= 0) return;

        var rand = IRandom.Instance;
        int assigned = 0;
        int attempts = 0;
        int maxAttempts = count * 10;
        var unassigned = allPlayersbySub.Where(pc => !pc.GetCustomSubRoles().Contains(role)).ToList();

        while (assigned < count && attempts < maxAttempts)
        {
            attempts++;
            if (chance < 100 && rand.Next(100) >= chance) continue;


            if (unassigned.Count == 0) unassigned = new List<PlayerControl>(allPlayersbySub);
            if (unassigned.Count == 0) break;

            var player = unassigned[rand.Next(0, unassigned.Count)];
            unassigned.Remove(player);
            PlayerState.GetByPlayerId(player.PlayerId).SetSubRole(role);
            Logger.Info("属性設定:" + player?.Data?.PlayerName + " = " + player.GetCustomRole().ToString() + " + " + role.ToString(), "AssignSubRoles");
            assigned++;
        }
    }

    private static List<PlayerControl> AssignCustomSubRolesFromList(CustomRoles role, List<PlayerControl> allPlayersbySub, int RawCount = -1)
    {
        if (allPlayersbySub == null || allPlayersbySub.Count <= 0) return null;
        var rand = IRandom.Instance;
        var count = Math.Clamp(RawCount, 0, allPlayersbySub.Count);
        if (RawCount == -1) count = Math.Clamp(role.GetCount(), 0, allPlayersbySub.Count);
        if (count <= 0) return null;
        List<PlayerControl> AssignedPlayers = new();

        for (var i = 0; i < count; i++)
        {
            var player = allPlayersbySub[rand.Next(0, allPlayersbySub.Count)];
            AssignedPlayers.Add(player);
            allPlayersbySub.Remove(player);
            PlayerState.GetByPlayerId(player.PlayerId).SetSubRole(role);
            Logger.Info("属性設定:" + player?.Data?.PlayerName + " = " + player.GetCustomRole().ToString() + " + " + role.ToString(), "AssignSubRoles");
        }
        return AssignedPlayers;
    }
}


[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetRole)), HarmonyPriority(Priority.High)]
public class RpcSetRoleReplacer
{
    public static bool doReplace = false;
    public static Dictionary<byte, CustomRpcSender> senders;
    public static List<(PlayerControl, RoleTypes)> StoragedData = new();

    public static List<CustomRpcSender> OverriddenSenderList;


    public static bool DoReplace() => doReplace;


    public static void RpcSetRoleDirect(PlayerControl target, RoleTypes role, PlayerControl sendTo)
    {
        if (target == null || sendTo == null) return;
        var writer = AmongUsClient.Instance.StartRpcImmediately(target.NetId, (byte)RpcCalls.SetRole, SendOption.Reliable, sendTo.GetClientId());
        writer.Write((ushort)role);
        writer.Write(true);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    public static bool Prefix(PlayerControl __instance, [HarmonyArgument(0)] RoleTypes roleType)
    {
        if (doReplace && senders != null)
        {
            StoragedData.Add((__instance, roleType));
            return false;
        }
        else return true;
    }


    public static void Release()
    {

        if (Options.CurrentGameMode == CustomGameMode.Standard)
        {
            foreach (var pair in StoragedData)
                pair.Item1.StartCoroutine(pair.Item1.CoSetRole(pair.Item2, false));
            doReplace = false;
            return;
        }


        if (senders == null)
        {
            foreach (var pair in StoragedData)
                pair.Item1.StartCoroutine(pair.Item1.CoSetRole(pair.Item2, false));
            doReplace = false;
            return;
        }


        foreach (var pc in Main.AllPlayerControls)
        {
            var playerInfo = GameData.Instance.GetPlayerById(pc.PlayerId);
            if (playerInfo != null && playerInfo.Disconnected)
                SelectRolesPatch.Disconnected.Add(pc.PlayerId);
        }

        foreach (var kvp in senders)
        {
            var sender = kvp.Value;


            if (OverriddenSenderList.Contains(sender)) continue;
            if (sender.CurrentState != CustomRpcSender.State.InRootMessage)
                throw new InvalidOperationException("A CustomRpcSender had Invalid State.");

            foreach (var pair in StoragedData)
            {

                pair.Item1.StartCoroutine(pair.Item1.CoSetRole(pair.Item2, false));

                var targetPc = Main.AllPlayerControls.FirstOrDefault(x => x.PlayerId == kvp.Key);
                if (targetPc == null) continue;

                sender.AutoStartRpc(pair.Item1.NetId, (byte)RpcCalls.SetRole, targetPc.GetClientId())
                    .Write((ushort)pair.Item2)
                    .Write(false)
                    .EndRpc();
            }
            sender.EndMessage();
        }

        doReplace = false;
    }

    public static void StartReplace(Dictionary<byte, CustomRpcSender> senders)
    {
        RpcSetRoleReplacer.senders = senders;
        StoragedData = new();
        OverriddenSenderList = new();
        doReplace = true;
    }


    public static void StartReplace()
    {
        RpcSetRoleReplacer.senders = null;
        StoragedData = new();
        OverriddenSenderList = new();
        doReplace = true;
    }
}


public static class StandardIntroHelper
{
    public static void ShowIntroForVanilla()
    {
        if (!AmongUsClient.Instance.AmHost) return;

        HudManagerCoShowIntroPatch.Cancel = false;

        GameDataSerializePatch.DontTouch = false;
        GameDataSerializePatch.SerializeMessageCount++;


        var stream = MessageWriter.Get(SendOption.Reliable);
        stream.StartMessage(5);
        stream.Write(AmongUsClient.Instance.GameId);
        {
            var data = PlayerControl.LocalPlayer.Data;
            data.Disconnected = true;
            stream.StartMessage(1);
            stream.WritePacked(data.NetId);
            data.Serialize(stream, false);
            stream.EndMessage();
        }
        stream.StartMessage(2);
        stream.WritePacked(PlayerControl.LocalPlayer.NetId);
        stream.Write((byte)RpcCalls.SetRole);
        stream.Write((ushort)RoleTypes.Crewmate);
        stream.Write(true);
        stream.EndMessage();

        int i = 0;
        foreach (var data in GameData.Instance.AllPlayers)
        {
            i++;
            data.Disconnected = false;
            if (i > 4) continue;
            var pc = Utils.GetPlayerById(data.PlayerId);
            var isDesync = pc?.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true;
            var originalRole = data.Role?.Role ?? RoleTypes.Crewmate;
            if (isDesync && data.Role != null)
                data.Role.Role = RoleTypes.Crewmate;
            stream.StartMessage(1);
            stream.WritePacked(data.NetId);
            data.Serialize(stream, false);
            stream.EndMessage();
            if (isDesync && data.Role != null)
                data.Role.Role = originalRole;
        }
        stream.EndMessage();
        AmongUsClient.Instance.SendOrDisconnect(stream);
        stream.Recycle();



        _ = new LateTask(() =>
        {
            if (!SelectRolesPatch.roleAssigned)
            {
                var sender = MessageWriter.Get(SendOption.Reliable);
                sender.StartMessage(5);
                sender.Write(AmongUsClient.Instance.GameId);
                int idx = 0;
                bool issend = false;
                bool hasData = false;
                foreach (var data in GameData.Instance.AllPlayers)
                {
                    idx++;
                    if (idx > 4)
                    {
                        if (issend)
                        {
                            sender = MessageWriter.Get(SendOption.Reliable);
                            sender.StartMessage(5);
                            sender.Write(AmongUsClient.Instance.GameId);
                            issend = false;
                        }
                        hasData = true;
                        data.Disconnected = false;
                        var pc2 = Utils.GetPlayerById(data.PlayerId);
                        var isDesync2 = pc2?.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true;
                        var originalRole2 = data.Role?.Role ?? RoleTypes.Crewmate;
                        if (isDesync2 && data.Role != null)
                            data.Role.Role = RoleTypes.Crewmate;
                        sender.StartMessage(1);
                        sender.WritePacked(data.NetId);
                        data.Serialize(sender, false);
                        sender.EndMessage();
                        if (isDesync2 && data.Role != null)
                            data.Role.Role = originalRole2;
                        if (sender.Length > 800)
                        {
                            issend = true;
                            sender.EndMessage();
                            AmongUsClient.Instance.SendOrDisconnect(sender);
                            sender.Recycle();
                        }
                    }
                }
                // プレイヤー数が4以下の場合このバッチにデータがないため、空パケットを送らない
                if (!issend && hasData)
                {
                    sender.EndMessage();
                    AmongUsClient.Instance.SendOrDisconnect(sender);
                    sender.Recycle();
                }
                else if (!issend)
                {
                    sender.Recycle();
                }
                // 上で 5 人目からを全員に送り直したので、第三陣営の人の画面ではもう一度「切断」に見せる
                foreach (var clientId in soloIntroClients.ToArray()) SendOthersDisconnected(clientId, true);


                _ = new LateTask(() =>
                {
                    RpcSetTasksPatch.SkipPatch = true;
                    foreach (var pc in Main.AllPlayerControls)
                    {
                        if (RpcSetTasksPatch.taskIds.TryGetValue(pc.PlayerId, out var taskids))
                            pc.Data.RpcSetTasks(taskids);
                        else
                        {
                            Logger.Error($"{pc?.Data?.PlayerName} => taskIds is null", "AssignTask");
                            pc.Data.RpcSetTasks(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(0));
                        }
                    }
                    RpcSetTasksPatch.SkipPatch = false;
                    foreach (var pc in Main.AllPlayerControls)
                        PlayerState.GetByPlayerId(pc.PlayerId).InitTask(pc);
                    GameData.Instance.RecomputeTaskCounts();
                    TaskState.InitialTotalTasks = GameData.Instance.TotalTasks;
                    Utils.SyncAllSettings();
                    Utils.NotifyRoles();
                }, 3f, "StandardIntro_SetTask");

                SelectRolesPatch.roleAssigned = true;
                GameDataSerializePatch.SerializeMessageCount--;
            }
        }, 0.75f, "StandardIntro_RestoreDisconnected");

        Intoro();
    }

    /// <summary>
    /// 自分の画面でだけインポスターの人に、本物のインポスター側の人をクルーに見せる。
    /// イントロの「仲間」の一覧に本物のインポスターが出てしまうので、イントロの前に送る(イントロの後にも同じものを送り直している)
    /// </summary>
    private static void HideRealImpostorsBeforeIntro(PlayerControl seer)
    {
        var clientId = seer.GetClientId();
        if (clientId == -1) return;
        foreach (var target in Main.AllPlayerControls)
        {
            if (target.PlayerId == seer.PlayerId) continue;
            if (!Roles.Crewmate.GuardDog.IsRealImpostorSide(target)) continue;
            target.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
        }
    }

    /// <summary>イントロの間、ほかの人を「切断」に見せている人(第三陣営)の clientId</summary>
    private static readonly HashSet<int> soloIntroClients = new();

    /// <summary>
    /// この人の画面でだけ、ほかの人を一時的に「切断」に見せる。本編のイントロは切断した人を仲間の一覧に出さないので、
    /// クルーのイントロでも自分一人だけが出る(第三陣営用。TownOfHost-Pko と同じ見せ方)
    /// </summary>
    private static void HideOthersForSoloIntro(int clientId)
    {
        if (clientId == -1) return;
        soloIntroClients.Add(clientId);
        SendOthersDisconnected(clientId, true);
    }

    private static void RestoreSoloIntro()
    {
        foreach (var clientId in soloIntroClients.ToArray()) SendOthersDisconnected(clientId, false);
        soloIntroClients.Clear();
    }

    /// <summary>clientId の人にだけ、ほかの人のデータを送る(disconnected = true なら「切断」として、false なら本当の状態で)</summary>
    private static void SendOthersDisconnected(int clientId, bool disconnected)
    {
        var client = AmongUsClient.Instance;
        MessageWriter stream = null;
        void Flush()
        {
            if (stream == null) return;
            stream.EndMessage();
            client.SendOrDisconnect(stream);
            stream.Recycle();
            stream = null;
        }
        foreach (var data in GameData.Instance.AllPlayers)
        {
            if (data == null || data.ClientId == clientId || data.Object == null) continue;
            if (stream == null)
            {
                stream = MessageWriter.Get(SendOption.Reliable);
                stream.StartMessage(6);
                stream.Write(client.GameId);
                stream.WritePacked(clientId);
            }
            var wasDisconnected = data.Disconnected;
            // 自分の画面でだけインポスターの人の役職は、ほかの人にはクルーとして送る(上のイントロの送り方と同じ)
            var isDesync = data.Object.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true;
            var originalRole = data.Role?.Role ?? RoleTypes.Crewmate;
            if (isDesync && data.Role != null) data.Role.Role = RoleTypes.Crewmate;
            if (disconnected) data.Disconnected = true;
            try
            {
                stream.StartMessage(1);
                stream.WritePacked(data.NetId);
                data.Serialize(stream, false);
                stream.EndMessage();
            }
            finally
            {
                data.Disconnected = wasDisconnected;
                if (isDesync && data.Role != null) data.Role.Role = originalRole;
            }
            if (stream.Length > 800) Flush();
        }
        Flush();
    }

    private static void Intoro()
    {
        soloIntroClients.Clear();

        foreach (var pc in Main.AllPlayerControls)
        {
            if (pc.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
            if (pc.GetClientId() == -1) continue;

            var role = pc.GetCustomRole();
            var roleInfo = role.GetRoleInfo();
            var roleType = role.GetRoleTypes();

            if (roleInfo?.IsDesyncImpostor == true && role.IsCrewmate())
            {
                pc.RpcSetRoleDesync(roleInfo.BaseRoleType.Invoke(), pc.GetClientId());
                foreach (var viewer in Main.AllPlayerControls)
                {
                    if (viewer.PlayerId == pc.PlayerId) continue;
                    if (viewer.GetClientId() == -1) continue;
                    pc.RpcSetRoleDesync(RoleTypes.Crewmate, viewer.GetClientId());
                }
                HideRealImpostorsBeforeIntro(pc);
                continue;
            }

            // 第三陣営: イントロでは「自分一人だけのクルー」に見せ、イントロの後に本当の役職に置き換える(TownOfHost-Pko と同じ見せ方)
            // (前はインポスターに見せていたので、本物のインポスターがイントロの仲間に出てしまっていた)
            if (role.IsNeutral() && !role.IsImpostor())
            {
                pc.RpcSetRoleDesync(RoleTypes.Crewmate, pc.GetClientId());
                HideOthersForSoloIntro(pc.GetClientId());
                continue;
            }

            if (roleInfo?.IsDesyncImpostor == true || role.IsMadmate())
            {
                if (role.IsCrewmate()) roleType = RoleTypes.Crewmate;
                else if (role.IsMadmate()) roleType = RoleTypes.Crewmate;
            }

            pc.RpcSetRoleDesync(roleType, pc.GetClientId());
            // 自分の画面でだけインポスターの人(ダークハイドなど)には、イントロの前に本物のインポスターをクルーに見せる
            if (roleInfo?.IsDesyncImpostor == true) HideRealImpostorsBeforeIntro(pc);


            foreach (var seen in Main.AllPlayerControls)
            {
                if (role.GetCustomRoleTypes() != CustomRoleTypes.Impostor) continue;
                if (seen.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor) continue;
                if (Roles.Impostor.Thanatophobia.IsHidden(pc) || Roles.Impostor.Thanatophobia.IsHidden(seen)) continue; // 自覚するまで仲間に見せない
                if (role.GetRoleInfo()?.IsDesyncImpostor == true) continue;
                if (seen.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true) continue;
                if (pc.GetCustomRole().GetRoleTypes() == RoleTypes.Phantom) continue;

                if (seen.PlayerId == pc.PlayerId) continue;
                var capPc = pc;
                var capSeen = seen;
                _ = new LateTask(() =>
                    capSeen.RpcSetRoleDesync(RoleTypes.Impostor, capPc.GetClientId()),
                    0.1f, "StandardIntro_ImpSync");
            }
        }


        new LateTask(() =>
        {
            foreach (var pc in Main.AllPlayerControls)
                pc.cosmetics.nameText.text = pc.name;
            PlayerControl.LocalPlayer.StopAllCoroutines();

            var hostCustomRole = PlayerControl.LocalPlayer.GetCustomRole();
            var hostRoleInfo = hostCustomRole.GetRoleInfo();
            var hostRoleType = (hostRoleInfo?.IsDesyncImpostor == true) ? RoleTypes.Crewmate : hostCustomRole.GetRoleTypes();
            if (hostRoleType != RoleTypes.Crewmate)
            {
                PlayerControl.LocalPlayer.SetRoleEx(hostRoleType);
                PlayerControl.LocalPlayer.RpcSetRoleDesync(hostRoleType, PlayerControl.LocalPlayer.GetClientId());
            }


            foreach (var pc in Main.AllPlayerControls)
            {
                if (pc.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
                if (pc.GetClientId() == -1) continue;
                if (pc.GetCustomRole().GetRoleTypes() != RoleTypes.Phantom) continue;
                // ファントムを全員に送ると、インポスターから見て仲間(ファントム)に見えてしまう。
                // ほかの人にクルーに見せる役職(ファントムが元のキルできるニュートラルなど)はここで送らない(本人にだけ後で送る)
                if (pc.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true) continue;
                pc.RpcSetRoleNormal(RoleTypes.Phantom, true);
                Modules.DesyncIntroFix.HideFromDesyncImpostors(pc); // Zero: 執行官などにイントロでインポスターが見えないように
            }

            HudManagerCoShowIntroPatch.Cancel = false;
            DestroyableSingleton<HudManager>.Instance.StartCoroutine(
                DestroyableSingleton<HudManager>.Instance.CoShowIntro());
            DestroyableSingleton<HudManager>.Instance.HideGameLoader();
            Utils.NotifyRoles();
            Logger.Info("ShowIntroForVanilla: CoShowIntro 呼び出し完了", "StandardIntro");
        }, 0.2f, "StandardIntro_ShowIntro");


        new LateTask(() =>
        {
            // 第三陣営の人の画面で「切断」に見せていたほかの人を元に戻す(イントロの仲間の一覧はもう決まっている)
            RestoreSoloIntro();
            foreach (var pc in Main.AllPlayerControls)
            {
                if (pc.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
                if (pc.GetClientId() == -1) continue;

                var role = pc.GetCustomRole();
                var roleInfo = role.GetRoleInfo();
                var roleType = role.GetRoleTypes();

                if (role.GetRoleInfo()?.IsDesyncImpostor == true || role.IsMadmate()
                    || role.IsNeutral())
                {
                    if (role.IsCrewmate()) roleType = RoleTypes.Crewmate;
                    else if (role.IsMadmate()) roleType = RoleTypes.Phantom;
                    else if (role.IsNeutral()) roleType = RoleTypes.Crewmate;
                }


                if (roleInfo?.IsDesyncImpostor == true)
                {
                    pc.RpcSetRoleDesync(roleInfo.BaseRoleType.Invoke(), pc.GetClientId());
                    foreach (var viewer in Main.AllPlayerControls)
                    {
                        if (viewer.PlayerId == pc.PlayerId) continue;
                        if (viewer.GetClientId() == -1) continue;
                        if (viewer.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
                        pc.RpcSetRoleDesync(RoleTypes.Crewmate, viewer.GetClientId());
                    }
                    continue;
                }

                var baseRole = roleInfo?.BaseRoleType?.Invoke() ?? roleType;
                pc.RpcSetRoleDesync(baseRole, pc.GetClientId());
            }
            HideImpostorsFromDesyncPlayers();
            Modules.JackalTeamSync.SyncAll();
        }, 2.2f, "StandardIntro_PostIntroRoleSync");

        _ = new LateTask(() => SetRole(), 5.5f, "StandardIntro_SetRole");
    }


    /// <summary>
    /// 追放画面の後に呼ぶ。自分の画面でだけインポスターの人を、ほかの人の画面でクルーに戻し、
    /// その人たちの画面では本物のインポスターをクルーに見せる
    /// </summary>
    public static void SyncDesyncViewers()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // 本物のインポスターが 1 人も生きていない時は、身代わり (ジャッカルなど) をインポスターのまま残す。
        // クルーに戻すと、客の画面でインポスターが 0 人になり、追放の後に暗転する (本家 Y も身代わりを戻さない)
        var realImpostorAlive = Main.AllAlivePlayerControls.Any(p => p.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor != true
            && p.GetCustomRole().GetRoleTypes() is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper);
        foreach (var pc in Main.AllPlayerControls)
        {
            if (!realImpostorAlive) break;
            if (pc.Data == null || pc.Data.Disconnected || !pc.IsAlive()) continue;
            if (pc.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor != true) continue;
            foreach (var viewer in Main.AllPlayerControls)
            {
                if (viewer.PlayerId == pc.PlayerId) continue;
                if (viewer.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
                if (viewer.Data == null || viewer.Data.Disconnected) continue;
                var viewerClientId = viewer.GetClientId();
                if (viewerClientId == -1) continue;
                pc.RpcSetRoleDesync(RoleTypes.Crewmate, viewerClientId);
            }
        }
        HideImpostorsFromDesyncPlayers();
    }

    /// <summary>
    /// 自分の画面でだけインポスターになっている役職(ジャッカル・白狐・九尾の狐など)の人には、
    /// 本物のインポスター側の人をクルーに見せる。インポスターのままだと、その人の画面では「インポスター仲間」になり、
    /// 会議で名前が赤く見えてインポスターが分かってしまう(キルもできない)
    /// </summary>
    public static void HideImpostorsFromDesyncPlayers()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (var seer in Main.AllPlayerControls)
        {
            if (seer.PlayerId == PlayerControl.LocalPlayer.PlayerId) continue;
            if (seer.Data == null || seer.Data.Disconnected || !seer.IsAlive()) continue;
            if (seer.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor != true) continue;
            var clientId = seer.GetClientId();
            if (clientId == -1) continue;

            foreach (var target in Main.AllPlayerControls)
            {
                if (target.PlayerId == seer.PlayerId) continue;
                if (target.Data == null || target.Data.Disconnected || !target.IsAlive()) continue;
                // 自分の画面でだけインポスターの人は、ほかの人の画面ではもともとクルー
                if (target.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true) continue;
                var roleType = target.GetCustomRole().GetRoleTypes();
                if (roleType is not (RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper)) continue;
                target.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
            }
        }
    }

    public static void SetRole()
    {
        if (!AmongUsClient.Instance.AmHost) return;


        _ = new LateTask(() =>
        {
            HudManagerCoShowIntroPatch.Cancel = false;

            foreach (var pc in Main.AllPlayerControls)
            {
                if (pc.PlayerId == PlayerControl.LocalPlayer.PlayerId && Options.EnableGM.GetBool()) continue;

                var role = pc.GetCustomRole();
                var roleInfo = role.GetRoleInfo();


                if (roleInfo?.IsDesyncImpostor ?? false) continue;

                var baseRole = roleInfo?.BaseRoleType?.Invoke() ?? RoleTypes.Crewmate;
                pc.RpcSetRoleDesync(baseRole, pc.GetClientId());
            }
            Main.IsSetRoleFinished = true;
        }, 2.0f, "StandardIntro_SetRoleDelay");
    }
}
