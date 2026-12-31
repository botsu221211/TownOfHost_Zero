using System;
using System.Collections.Generic;
using AmongUs.Data;
using AmongUs.GameOptions;
using HarmonyLib;
using InnerNet;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles;
using TownOfHostZero.Roles.AddOns.Common;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Neutral;
using static TownOfHostZero.Translator;

namespace TownOfHostZero
{
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
    class OnGameJoinedPatch
    {
        public static void Postfix(AmongUsClient __instance)
        {
            try
            {
                // wait for options loaded in a non-blocking manner
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!Options.IsLoaded && sw.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);

                Logger.Info($"{__instance?.GameId}に参加", "OnGameJoined");
                Main.playerVersion = new Dictionary<byte, PlayerVersion>();
                try { RPC.RpcVersionCheck(); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                try { if (SoundManager.Instance != null) SoundManager.Instance.ChangeAmbienceVolume(DataManager.Settings.Audio.AmbienceVolume); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }

                ChatUpdatePatch.DoBlockChat = false;
                Modules.RoleCollection.DropPrivateMessages();
                GameStates.InGame = false;
                try { ErrorText.Instance.Clear(); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                if (AmongUsClient.Instance.AmHost) //以下、ホストのみ実行
                {
                    if (Main.NormalOptions != null && Main.NormalOptions.KillCooldown == 0f)
                        Main.NormalOptions.KillCooldown = Main.LastKillCooldown.Value;

                    try { AURoleOptions.SetOpt(Main.NormalOptions.Cast<IGameOptions>()); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                    if (AURoleOptions.ShapeshifterCooldown == 0f)
                        AURoleOptions.ShapeshifterCooldown = Main.LastShapeshifterCooldown.Value;

                    _ = new LateTask(() =>
                    {
                        try
                        {
                            if (Main.KillFlashAfterDeadByHost.Value && PlayerControl.LocalPlayer != null)
                            {
                                Main.KillFlashAfterDead.Add(PlayerControl.LocalPlayer.Data.PlayerName);
                            }
                        }
                        catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                    }, 3f, "KillFlashAfterDeadByHost");
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"OnGameJoinedPatch.Postfix で例外: {ex.Message}", "OnGameJoinedPatch");
                Logger.Exception(ex, "OnGameJoinedPatch");
            }
        }
    }
    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.DisconnectInternal))]
    class DisconnectInternalPatch
    {
        public static void Prefix(InnerNetClient __instance, DisconnectReasons reason, string stringReason)
        {
            try
            {
                Logger.Info($"切断(理由:{reason}:{stringReason}, ping:{__instance?.Ping})", "Session");
                // 送りすぎなどで切断された時は、直前に送った通信を書き出す
                if (reason is DisconnectReasons.Hacking or DisconnectReasons.Error) Modules.RpcTrace.Dump($"{reason}");

                if (AmongUsClient.Instance.AmHost && GameStates.InGame)
                {
                    // 試合中はホスト自身の設定が「ホスト用に書き換えた設定」(会議の前の視界 0 など)になっている。
                    // そのまま切断されると部屋の設定として残るので、試合前の設定に戻す
                    try
                    {
                        if (Main.RealOptionsData != null)
                        {
                            Main.RealOptionsData.Restore(GameOptionsManager.Instance.CurrentGameOptions);
                            if (GameOptionsManager.Instance.GameHostOptions != null)
                                Main.RealOptionsData.Restore(GameOptionsManager.Instance.GameHostOptions);
                        }
                    }
                    catch (Exception ex) { Logger.Warn($"設定を戻せませんでした: {ex.Message}", "Session"); }
                    GameManager.Instance.RpcEndGame(GameOverReason.ImpostorDisconnect, false);
                }

                CustomRoleManager.Dispose();
            }
            catch (Exception ex)
            {
                Logger.Warn($"DisconnectInternalPatch.Prefix failed: {ex.Message}", "DisconnectInternalPatch");
            }
        }
    }
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerJoined))]
    class OnPlayerJoinedPatch
    {
        public static void Postfix(AmongUsClient __instance, [HarmonyArgument(0)] ClientData client)
        {
            try
            {
                if (client == null) return;
                Logger.Info($"{client.PlayerName}(ClientID:{client.Id}(HashedPUID:{Blacklist.BlacklistHash.ToHash(client.ProductUserId)}))が参加", "Session");
                if (AmongUsClient.Instance.AmHost && client.FriendCode == "" && Options.KickPlayerFriendCodeNotExist.GetBool())
                {
                    AmongUsClient.Instance.KickPlayer(client.Id, false);
                    Logger.SendInGame(string.Format(GetString("Message.KickedByNoFriendCode"), client.PlayerName));
                    Logger.Info($"フレンドコードがないプレイヤー{client?.PlayerName}({client.ProductUserId})をキックしました。", "Kick");
                }
                if (DestroyableSingleton<FriendsListManager>.Instance.IsPlayerBlockedUsername(client.FriendCode) && AmongUsClient.Instance.AmHost)
                {
                    AmongUsClient.Instance.KickPlayer(client.Id, true);
                    Logger.Info($"ブロック済みのプレイヤー{client?.PlayerName}({client.FriendCode})({client.ProductUserId})をBANしました。", "BAN");
                }
                BanManager.CheckBanPlayer(client);
                BanManager.CheckDenyNamePlayer(client);
                try { RPC.RpcVersionCheck(); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                Modules.ReadyCheck.OnPlayerJoined();
                Modules.LobbyTag.OnPlayerJoined();
            }
            catch (Exception ex)
            {
                Logger.Warn($"OnPlayerJoinedPatch.Postfix で例外: {ex.Message}", "OnPlayerJoinedPatch");
                Logger.Exception(ex, "OnPlayerJoinedPatch");
            }
        }
    }
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft))]
    class OnPlayerLeftPatch
    {
        static void Prefix([HarmonyArgument(0)] ClientData data)
        {
            try
            {
                if (data == null || data.Character == null) return;
                Modules.ReadyCheck.OnPlayerLeft(data.Character.PlayerId);

                if (CustomRoles.Executioner.IsPresent())
                    Executioner.ChangeRoleByTarget(data.Character.PlayerId);

                VentEnterTask.TaskRemove(data.Character.PlayerId);
            }
            catch (Exception ex)
            {
                Logger.Warn($"OnPlayerLeftPatch.Prefix failed: {ex.Message}", "OnPlayerLeftPatch");
            }
        }
        public static void Postfix(AmongUsClient __instance, [HarmonyArgument(0)] ClientData data, [HarmonyArgument(1)] DisconnectReasons reason)
        {
            bool isFailure = false;
            try
            {
                if (data == null || data.Character == null)
                {
                    // 入ってすぐ(キャラができる前)に抜けた人。片付けるものが無いのでエラーにはしない
                    // (前は「ロビーを作り直してください」と出ていた)
                    Logger.Warn($"退出者のPlayerInfoがnull - 名前:{data?.PlayerName ?? "(不明)"}, 理由:{reason}", nameof(OnPlayerLeftPatch));
                }
                else
                {
                    if (GameStates.IsInGame)
                    {
                        if (data.Character.Is(CustomRoles.Lovers) && !data.Character.Data.IsDead)
                        {
                            foreach (var lovers in Lovers.playersList.ToArray()) // 中で外すので写しを回す
                            {
                                Lovers.playersList.Remove(lovers);
                                PlayerState.GetByPlayerId(lovers.PlayerId).RemoveSubRole(CustomRoles.Lovers);
                            }
                        }
                        var state = PlayerState.GetByPlayerId(data.Character.PlayerId);
                        bool wasAlive = !state.IsDead;
                        if (state.DeathReason == CustomDeathReason.etc) //死因が設定されていなかったら
                        {
                            state.DeathReason = CustomDeathReason.Disconnected;
                            state.SetDead();
                        }
                        AntiBlackout.OnDisconnect(data.Character.Data);
                        PlayerGameOptionsSender.RemoveSender(data.Character);
                        if (wasAlive) Modules.AutoAbort.OnAliveDisconnected();
                    }
                    Main.playerVersion.Remove(data.Character.PlayerId);
                    Modules.RoleCollection.DropPrivateMessages(data.Character.PlayerId);
                    // 指定闇鍋: 抜けた人が入れた役職をオフにする
                    Modules.DesignatedMix.OnPlayerLeft(data.FriendCode, data.PlayerName);
                    Logger.Info($"{data.PlayerName}(ClientID:{data.Id})が切断(理由:{reason}, ping:{AmongUsClient.Instance.Ping})", "Session");
                }
            }
            catch (Exception e)
            {
                Logger.Warn("切断処理中に例外が発生", nameof(OnPlayerLeftPatch));
                Logger.Exception(e, nameof(OnPlayerLeftPatch));
                isFailure = true;
            }

            if (isFailure)
            {
                Logger.Warn($"正常に完了しなかった切断 - 名前:{(data == null || data.PlayerName == null ? "(不明)" : data.PlayerName)}, 理由:{reason}, ping:{AmongUsClient.Instance.Ping}", "Session");
                try { ErrorText.Instance.AddError(AmongUsClient.Instance.GameState is InnerNetClient.GameStates.Started ? ErrorCode.OnPlayerLeftPostfixFailedInGame : ErrorCode.OnPlayerLeftPostfixFailedInLobby); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
            }
        }
    }
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.CreatePlayer))]
    class CreatePlayerPatch
    {
        public static void Postfix(AmongUsClient __instance, [HarmonyArgument(0)] ClientData client)
        {
            try
            {
                if (!AmongUsClient.Instance.AmHost) return;
                if (client == null) return;
                // 試合の後なら、試合結果の後に役職図鑑のお知らせを出す
                Modules.RoleCollection.OnHostReturnedToLobby();
                Modules.MatchHighlights.OnHostReturnedToLobby();
                // 前の試合でエラーがあれば全員に知らせる
                Modules.MatchErrors.OnHostReturnedToLobby();
                _ = new LateTask(() =>
                {
                    try
                    {
                        if (client.Character == null) return;
                        if (client.Character.PlayerId == PlayerControl.LocalPlayer.PlayerId) return;
                        if (AmongUsClient.Instance.IsGamePublic) Utils.SendMessageAutoSplit(string.Format(GetString("Message.AnnounceUsingTOH"), Main.PluginVersion), true, sendTo: client.Character.PlayerId);
                        // コマンドの使い方の案内(入ってきた本人にだけ届く)
                        Utils.SendMessageAutoSplit(string.Format(GetString("Message.CommandGuide"), Main.ModColor, Main.ModName, Main.PluginVersion), true, sendTo: client.Character.PlayerId);
                        // 指定闇鍋の最中なら使い方も知らせる
                        Modules.DesignatedMix.SendGuideTo(client.Character);
                        TemplateManager.SendTemplate("welcome", client.Character.PlayerId, true);
                        Modules.FirstVisitGuide.OnJoined(client.Character); // Zero: 初めて来た人に /g
                    }
                    catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                }, 3f, "Welcome Message");
                if (Options.AutoDisplayLastResult.GetBool() && PlayerState.AllPlayerStates.Count != 0 && Main.clientIdList.Contains(client.Id))
                {
                    _ = new LateTask(() =>
                    {
                        try
                        {
                            if (!AmongUsClient.Instance.IsGameStarted && client.Character != null)
                            {
                                Main.isChatCommand = true;
                                Utils.ShowLastResult(client.Character.PlayerId);
                            }
                        }
                        catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                    }, 3f, "DisplayLastRoles");
                }
                if (Options.AutoDisplayKillLog.GetBool() && PlayerState.AllPlayerStates.Count != 0 && Main.clientIdList.Contains(client.Id))
                {
                    _ = new LateTask(() =>
                    {
                        try
                        {
                            if (!GameStates.IsInGame && client.Character != null)
                            {
                                Main.isChatCommand = true;
                                Utils.ShowKillLog(client.Character.PlayerId);
                            }
                        }
                        catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                    }, 3.2f, "DisplayKillLog");
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"CreatePlayerPatch.Postfix で例外: {ex.Message}", "CreatePlayerPatch");
                Logger.Exception(ex, "CreatePlayerPatch");
            }
        }
    }
}
