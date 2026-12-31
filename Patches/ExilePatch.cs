using AmongUs.Data;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using System.Collections;
using TownOfHostZero.Roles.AddOns.Common;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Crewmate;
using TownOfHostZero.Roles.Neutral;
using AmongUs.GameOptions;
namespace TownOfHostZero
{
    class ExileControllerWrapUpPatch
    {
        public static NetworkedPlayerInfo AntiBlackout_LastExiled;
        [HarmonyPatch(typeof(ExileController), nameof(ExileController.WrapUp))]
        class BaseExileControllerPatch
        {
            public static void Postfix(ExileController __instance)
            {
                try
                {
                    WrapUpPostfix(__instance.initData.networkedPlayer);
                }
                finally
                {
                    WrapUpFinalizer(__instance.initData.networkedPlayer);
                }
            }
        }

        [HarmonyPatch(typeof(AirshipExileController), nameof(AirshipExileController.Animate))]
        class AirshipExileControllerPatch
        {
            public static void Postfix(AirshipExileController __instance, ref Il2CppSystem.Collections.IEnumerator __result)
            {
                __result = WrapAnimateCoroutine(__instance, __result).WrapToIl2Cpp();
            }
            static System.Collections.IEnumerator WrapAnimateCoroutine(AirshipExileController instance, Il2CppSystem.Collections.IEnumerator original)
            {
                while (original.MoveNext())
                {
                    yield return original.Current;
                }
                try
                {
                    WrapUpPostfix(instance.initData.networkedPlayer);
                }
                finally
                {
                    WrapUpFinalizer(instance.initData.networkedPlayer);
                }
            }
        }
        static void WrapUpPostfix(NetworkedPlayerInfo exiled)
        {
            if (AntiBlackout.OverrideExiledPlayer)
            {
                exiled = AntiBlackout_LastExiled;
            }

            bool DecidedWinner = false;
            if (AmongUsClient.Instance.AmHost)
            {
                AntiBlackout.RestoreIsDead(doSend: false);
                if (exiled != null)
                {
                    var role = exiled.GetCustomRole();
                    var info = role.GetRoleInfo();
                    //霊界用暗転バグ対処
                    if (!AntiBlackout.OverrideExiledPlayer && info?.IsDesyncImpostor == true)
                        exiled.Object?.ResetPlayerCam(1f);

                    exiled.IsDead = true;
                    PlayerState.GetByPlayerId(exiled.PlayerId).DeathReason = CustomDeathReason.Vote;

                    foreach (var roleClass in System.Linq.Enumerable.ToArray(CustomRoleManager.AllActiveRoles.Values))
                    {
                        // 1 つの役職でエラーが起きても、ほかの役職と追放の処理は続ける
                        try { roleClass.OnExileWrapUp(exiled, ref DecidedWinner); }
                        catch (System.Exception ex) { Modules.MatchErrors.Report($"{Utils.GetRoleName(roleClass.Player.GetCustomRole())}の追放後の処理", ex); }
                    }
                    Sending.OnExileWrapUp(exiled.Object);

                    if (CustomWinnerHolder.WinnerTeam != CustomWinner.Terrorist) PlayerState.GetByPlayerId(exiled.PlayerId).SetDead();
                }
                AntiBlackout.SendGameData();
            }
            AfterMeetingTasks();
        }
        static void AfterMeetingTasks()
        {
            if (AmongUsClient.Instance.AmHost)
            {
                if (CustomWinnerHolder.WinnerTeam is not CustomWinner.Default) return;
                // 自分の画面でだけインポスターの人を、ほかの人の画面でクルーに戻す(暗転対策の身代わりを解く)
                StandardIntroHelper.SyncDesyncViewers();
                // ランダムスポーン
                switch ((MapNames)Main.NormalOptions.MapId)
                {
                    case MapNames.Skeld:
                        if (Options.RandomSpawn_Skeld.GetBool())
                        {
                            Main.AllPlayerControls.Do(new RandomSpawn.SkeldSpawnMap().RandomTeleport);
                        }
                        break;
                    case MapNames.MiraHQ:
                        if (Options.RandomSpawn_MiraHQ.GetBool())
                        {
                            Main.AllPlayerControls.Do(new RandomSpawn.MiraHQSpawnMap().RandomTeleport);
                        }
                        break;
                    case MapNames.Polus:
                        if (Options.RandomSpawn_Polus.GetBool())
                        {
                            Main.AllPlayerControls.Do(new RandomSpawn.PolusSpawnMap().RandomTeleport);
                        }
                        break;
                    case MapNames.Fungle:
                        if (Options.RandomSpawn_Fungle.GetBool())
                        {
                            Main.AllPlayerControls.Do(new RandomSpawn.FungleSpawnMap().RandomTeleport);
                        }
                        break;
                }
            }
            FallFromLadder.Reset();
            Utils.CountAlivePlayers(true);
            Utils.AfterMeetingTasks();
            Utils.NotifyRoles();
            Utils.SyncAllSettings();
        }

        static void WrapUpFinalizer(NetworkedPlayerInfo exiled)
        {
            if (AmongUsClient.Instance.AmHost)
            {
                // 人狼モード: 夜のキル → すぐ強制会議
                Modules.WerewolfMode.AfterMeeting();
                _ = new LateTask(() =>
                {
                    exiled = AntiBlackout_LastExiled;
                    if (AntiBlackout.OverrideExiledPlayer &&
                        exiled != null &&
                        exiled.Object != null)
                    {
                        exiled.Object.RpcExileV3();
                        // 追放を伏せた時に本人の画面でクルーに見せていた役職を、本当の幽霊に戻す
                        AntiBlackout.RestoreHiddenExiledRole(exiled.Object);
                    }
                }, 0.5f, "Restore IsDead Task");

                _ = new LateTask(() =>
                {
                    Main.AfterMeetingDeathPlayers.Do(x =>
                    {
                        (byte playerId, CustomDeathReason reason) = (x.Key, x.Value);

                        var player = Utils.GetPlayerById(playerId);
                        var roleClass = CustomRoleManager.GetByPlayerId(playerId);
                        var requireResetCam = player?.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true;
                        var state = PlayerState.GetByPlayerId(playerId);
                        Logger.Info($"{player.GetNameWithRole()}を{reason}で死亡させました", "AfterMeetingDeath");
                        state.DeathReason = reason;
                        player?.RpcExileV3();
                        if (reason == CustomDeathReason.FollowingSuicide)
                            player?.RpcMurderPlayerToClients();
                        state.SetDead();
                        if (reason == CustomDeathReason.Suicide)
                            player?.SetRealKiller(player, true);
                        if (requireResetCam)
                            player?.ResetPlayerCam(1f);
                        Executioner.ChangeRoleByTarget(playerId);
                        if (roleClass is Jackal jackal)
                            Jackal.CheckPromoted();
                    });
                    Main.AfterMeetingDeathPlayers.Clear();
                }, 0.6f, "AfterMeetingDeathPlayers Task");


                _ = new LateTask(() =>
                {
                    if (CustomWinnerHolder.WinnerTeam is not CustomWinner.Default) return;
                    foreach (var pc in Main.AllPlayerControls)
                    {
                        var state = PlayerState.GetByPlayerId(pc.PlayerId);
                        state.IsBlackOut = false;
                    }
                    Utils.SyncAllSettings();
                }, 1.0f, "AfterMeeting_SetKillCooldown");
            }

            GameStates.AlreadyDied |= !Utils.IsAllAlive;
            RemoveDisableDevicesPatch.UpdateDisableDevices();
            SoundManager.Instance.ChangeAmbienceVolume(DataManager.Settings.Audio.AmbienceVolume);

            Logger.Info("タスクフェイズ開始", "Phase");
        }
    }


    [HarmonyPatch(typeof(PbExileController), nameof(PbExileController.PlayerSpin))]
    class PolusExileHatFixPatch
    {
        public static void Prefix(PbExileController __instance)
        {
            __instance.Player.cosmetics.hat.transform.localPosition = new(-0.2f, 0.6f, 1.1f);
        }
    }
}