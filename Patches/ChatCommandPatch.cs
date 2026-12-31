using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Assets.CoreScripts;
using HarmonyLib;
using Hazel;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Crewmate;
using TownOfHostZero.Roles.Madmate;
using static TownOfHostZero.Translator;

namespace TownOfHostZero
{
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.SendChat))]
    partial class ChatCommands
    {
        public static List<string> ChatHistory = new();
        private static Dictionary<CustomRoles, string> roleCommands;

        /// <summary>
        /// コマンドを空白で分ける。全角で打たれたコマンド(／ｋｉｌｌ　１ など)も読めるよう、
        /// コマンド名や色・番号などは半角にする(/c と /say の本文は打ったまま)
        /// </summary>
        public static string[] SplitCommand(string text)
        {
            if (string.IsNullOrEmpty(text)) return new[] { text ?? "" };
            var head = text.TrimStart();
            if (!(head.StartsWith("/") || head.StartsWith("／"))) return text.Split(' ');
            var parts = text.Replace('\u3000', ' ').Split(' ');
            int offset = Modules.ChatInput.ToHalfWidth(parts[0]).ToLower() == "/cmd" ? 1 : 0;
            var cmd = offset < parts.Length ? Modules.ChatInput.ToHalfWidth(parts[offset]).ToLower().TrimStart('/') : "";
            int bodyStart = cmd == "c" ? offset + 2 : cmd == "say" ? offset + 1 : int.MaxValue;
            for (int i = 0; i < parts.Length && i < bodyStart; i++)
                parts[i] = Modules.ChatInput.ToHalfWidth(parts[i]);
            return parts;
        }

        public static bool Prefix(ChatController __instance)
        {
            if (__instance.freeChatField.textArea.text == "") return __instance.quickChatField.Visible;
            __instance.timeSinceLastMessage = 3f;
            var text = __instance.freeChatField.textArea.text;
            if (ChatHistory.Count == 0 || ChatHistory[^1] != text) ChatHistory.Add(text);
            ChatControllerUpdatePatch.CurrentHistorySelection = ChatHistory.Count;
            string[] args = SplitCommand(text);
            string subArgs = "";
            var canceled = false;
            var cancelVal = "";
            Main.isChatCommand = true;
            Logger.Info(text, "SendChat");

            var hasCmdPrefix = args[0] == "/cmd" && args.Length >= 2;
            Modules.HostPrivateCommand.Begin(hasCmdPrefix, args); // TOH_Zero: ホストの /cmd 付きはホストにだけ出す
            if (hasCmdPrefix)
            {
                string cmdArg = args[1].StartsWith("/") ? args[1] : "/" + args[1];
                string[] newArgs = new string[args.Length - 1];
                newArgs[0] = cmdArg;
                for (int i = 2; i < args.Length; i++) newArgs[i - 1] = args[i];
                args = newArgs;
                text = string.Join(" ", args);
            }

            args = NormalizeArgs(args);

            var tag = !PlayerControl.LocalPlayer.Data.IsDead ? "SendChatHost" : "SendChatDeadHost";
            if (text.StartsWith("試合結果:") || text.StartsWith("キル履歴:")) tag = "SendSystemChat";
            VoiceReader.ReadHost(text, tag);

            // ホストは /cmd なしでもコマンドを使えるように、それ以外は /cmd 必須
            if (!hasCmdPrefix && !AmongUsClient.Instance.AmHost)
            {
                Main.isChatCommand = false;
                // 送信せず/cmdつきに自動で書き換えて送る
                if (args[0].StartsWith("/") && args[0] != "/cmd")
                {
                    __instance.freeChatField.textArea.SetText($"/cmd {text.TrimStart('/')}");
                    SendCommandFailedMessage(PlayerControl.LocalPlayer);
                    return false;
                }
                return true;
            }

            switch (args[0])
            {
                case "/dump":
                    canceled = true;
                    Utils.DumpLog();
                    break;
                case "/v":
                case "/version":
                    canceled = true;
                    string version_text = "";
                    foreach (var kvp in Main.playerVersion.OrderBy(pair => pair.Key))
                    {
                        version_text += $"{kvp.Key}:{Utils.GetPlayerById(kvp.Key)?.Data?.PlayerName}:{kvp.Value.forkId}/{kvp.Value.version}({kvp.Value.tag})\n";
                    }
                    if (version_text != "") HudManager.Instance.Chat.AddChat(PlayerControl.LocalPlayer, version_text);
                    break;
                default:
                    Main.isChatCommand = false;
                    break;
            }
            if (AmongUsClient.Instance.AmHost)
            {
                Main.isChatCommand = true;
                switch (args[0]?.ToLower())
                {
#if DEBUG
                    case "/sr":
                    case "/selectroles":
                        canceled = true;
                        SelectRolesCommand(args);
                        break;
#endif
                    case "/win":
                    case "/winner":
                        canceled = true;
                        Utils.SendMessageAutoSplit("Winner: " + string.Join(",", Main.winnerList.Select(b => Main.AllPlayerNames[b])), true);
                        break;

                    case "/l":
                    case "/lastresult":
                        canceled = true;
                        Utils.ShowLastResult();
                        break;

                    case "/kl":
                    case "/killlog":
                        canceled = true;
                        Utils.ShowKillLog();
                        break;

                    case "/r":
                    case "/rename":
                        canceled = true;
                        Main.nickName = args.Length > 1 ? Main.nickName = args[1] : "";
                        break;

                    case "/hn":
                    case "/hidename":
                        canceled = true;
                        Main.HideName.Value = args.Length > 1 ? args.Skip(1).Join(delimiter: " ") : Main.HideName.DefaultValue.ToString();
                        GameStartManagerPatch.HideName.text = Main.HideName.Value;
                        break;

                    case "/a":
                    case "/all":
                        canceled = true;
                        if (args.Length >= 2 && args[1] is "r" or "roles")
                            Utils.ShowAllRoles(byte.MaxValue, Utils.ParseTeamFilter(args.Length < 3 ? "" : args[2]));
                        else ReplyAllRolesUsage(PlayerControl.LocalPlayer);
                        break;

                    case "/n":
                    case "/now":
                        canceled = true;
                        subArgs = args.Length < 2 ? "" : args[1];
                        switch (subArgs)
                        {
                            case "r":
                            case "roles":
                                Utils.ShowActiveRoles(byte.MaxValue, Utils.ParseTeamFilter(args.Length < 3 ? "" : args[2]));
                                break;
                            case "v":
                            case "vanilla":
                                Utils.ShowVanillaSetting();
                                break;
                            default:
                                Utils.ShowActiveSettings(byte.MaxValue, Utils.ParseTeamFilter(subArgs));
                                break;
                        }
                        break;

                    case "/add":
                    case "/追加":
                        canceled = true;
                        // 指定闇鍋で好きな役職を入れる
                        Modules.DesignatedMix.TryPick(PlayerControl.LocalPlayer, string.Join(" ", args.Skip(1)));
                        break;

                    case "/w":
                        canceled = true;
                        if (!GameStates.IsInGame) break;
                        subArgs = args.Length < 2 ? "" : args[1];
                        switch (subArgs)
                        {
                            case "crewmate":
                                GameManager.Instance.enabled = false;
                                CustomWinnerHolder.WinnerTeam = CustomWinner.Crewmate;
                                foreach (var player in Main.AllPlayerControls.Where(pc => pc.Is(CustomRoleTypes.Crewmate)))
                                {
                                    CustomWinnerHolder.WinnerIds.Add(player.PlayerId);
                                }
                                GameEndChecker.StartEndGame(GameOverReason.CrewmatesByTask);
                                break;
                            case "impostor":
                                GameManager.Instance.enabled = false;
                                CustomWinnerHolder.WinnerTeam = CustomWinner.Impostor;
                                foreach (var player in Main.AllPlayerControls.Where(pc => pc.Is(CustomRoleTypes.Impostor) || pc.Is(CustomRoleTypes.Madmate)))
                                {
                                    CustomWinnerHolder.WinnerIds.Add(player.PlayerId);
                                }
                                GameEndChecker.StartEndGame(GameOverReason.ImpostorsByKill);
                                break;
                            case "none":
                                GameManager.Instance.enabled = false;
                                CustomWinnerHolder.WinnerTeam = CustomWinner.None;
                                GameEndChecker.StartEndGame(GameOverReason.ImpostorsByKill);
                                break;
                            case "jackal":
                                GameManager.Instance.enabled = false;
                                CustomWinnerHolder.WinnerTeam = CustomWinner.Jackal;
                                GameEndChecker.StartEndGame(GameOverReason.ImpostorsByKill);
                                break;

                            default:
                                __instance.AddChat(PlayerControl.LocalPlayer, "crewmate | impostor | jackal | none");
                                cancelVal = "/w";
                                break;
                        }
                        ShipStatus.Instance.RpcUpdateSystem(SystemTypes.Admin, 0);
                        break;

                    case "/dis":
                        canceled = true;
                        subArgs = args.Length < 2 ? "" : args[1];
                        switch (subArgs)
                        {
                            case "crewmate":
                                GameManager.Instance.enabled = false;
                                GameManager.Instance.RpcEndGame(GameOverReason.CrewmateDisconnect, false);
                                break;

                            case "impostor":
                                GameManager.Instance.enabled = false;
                                GameManager.Instance.RpcEndGame(GameOverReason.ImpostorDisconnect, false);
                                break;

                            default:
                                __instance.AddChat(PlayerControl.LocalPlayer, "crewmate | impostor");
                                cancelVal = "/dis";
                                break;
                        }
                        ShipStatus.Instance.RpcUpdateSystem(SystemTypes.Admin, 0);
                        break;

                    case "/h":
                    case "/help":
                        canceled = true;
                        subArgs = args.Length < 2 ? "" : args[1];
                        switch (subArgs)
                        {
                            case "r":
                            case "roles":
                                subArgs = args.Length < 3 ? "" : args[2];
                                GetRolesInfo(subArgs);
                                break;

                            case "n":
                            case "now":
                                Utils.ShowActiveSettingsHelp(byte.MaxValue, Utils.ParseTeamFilter(args.Length < 3 ? "" : args[2]));
                                break;

                            default:
                                Utils.ShowHelp(subArgs);
                                break;
                        }
                        break;

                    case "/m":
                    case "/myrole":
                        canceled = true;
                        if (!AmongUsClient.Instance.IsGameStarted) { ReplyMyRoleLobby(PlayerControl.LocalPlayer); break; }

                        Utils.ShowMyRoleInfo(PlayerControl.LocalPlayer, PlayerControl.LocalPlayer.PlayerId);
                        break;

                    case "/t":
                    case "/template":
                        canceled = true;
                        if (args.Length > 1) TemplateManager.SendTemplate(args[1]);
                        else HudManager.Instance.Chat.AddChat(PlayerControl.LocalPlayer, $"{GetString("ForExample")}:\n{args[0]} test");
                        break;

                    case "/mw":
                    case "/messagewait":
                        canceled = true;
                        if (args.Length > 1 && float.TryParse(args[1], out float sec))
                        {
                            Main.MessageWait.Value = sec;
                            Utils.SendMessageAutoSplit(string.Format(GetString("Message.SetToSeconds"), sec), true, sendTo: 0);
                        }
                        else Utils.SendMessageAutoSplit($"{GetString("Message.MessageWaitHelp")}\n{GetString("ForExample")}:\n{args[0]} 3", true, sendTo: 0);
                        break;

                    case "/say":
                        canceled = true;
                        if (args.Length > 1)
                            Utils.SendMessageAutoSplit(args.Skip(1).Join(delimiter: " "), true, $"<color=#ff0000>{GetString("MessageFromTheHost")}</color>");
                        break;

                    case "/exile":
                        canceled = true;
                        if (args.Length < 2 || !int.TryParse(args[1], out int id)) break;
                        Utils.GetPlayerById(id)?.RpcExileV3();
                        break;

                    case "/vo":
                    case "/voice":
                        canceled = true;
                        if (args.Length > 1 && args[1] == "reset")
                        {
                            VoiceReader.ResetVoiceNo();
                        }
                        else if (args.Length > 1 && args[1] == "random")
                        {
                            VoiceReader.SetRandomVoiceNo();
                        }
                        else if (args.Length > 1 && int.TryParse(args[1], out int voiceNo))
                        {
                            var name = VoiceReader.SetHostVoiceNo(voiceNo);
                            if (name != null && name != "")
                            {
                                Utils.SendMessageAutoSplit(string.Format(GetString("Message.VoiceChangeHost"), name), true, sendTo: 0);
                            }
                        }
                        else
                        {
                            Utils.SendMessageAutoSplit(VoiceReader.GetVoiceIdxMsg(), true, sendTo: 0);
                        }
                        break;

                    case "/killflash":
                    case "/kf":
                        canceled = true;
                        Utils.SetKillFlashAfterDead(PlayerControl.LocalPlayer, true);
                        break;

                    case "/brackout":
                    case "/bo":
                        canceled = true;
                        if (GameStates.InGame)
                            Main.AllPlayerControls.Do(pc => pc.KillFlash());
                        break;

                    //case "/offhat":
                    //case "/offskin":
                    //case "/offvisor":
                    //case "/offpet":
                    //case "/offskinall":
                    //    canceled = true;
                    //    if (args.Length > 1)
                    //    {
                    //        var colorName = args[1];
                    //        var skinTarget = Utils.GetPlayerByColorName(colorName);
                    //        if (skinTarget != null)
                    //        {
                    //            var hat = args[0] == "/offhat" || args[0] == "/offskinall";
                    //            var skin = args[0] == "/offskin" || args[0] == "/offskinall";
                    //            var visor = args[0] == "/offvisor" || args[0] == "/offskinall";
                    //            var pet = args[0] == "/offpet" || args[0] == "/offskinall";
                    //            SkinControle.RpcSetSkin(skinTarget, hat, skin, visor, pet);
                    //            Utils.SendMessageAutoSplit($"ホストにより {SkinControle.GetSetTypeName(hat, skin, visor, pet)} がリセットにされました", true, sendTo: skinTarget.PlayerId);
                    //        }
                    //    }
                    //    break;

                    default:
                        // TOH_Zero で足したコマンド(ChatCommandPatch.Zero.cs)
                        if (!HandleZeroHostCommand(args, ref canceled))
                        {
                            Main.isChatCommand = false;
                            if (!canceled) ReplyUnknownCommand(PlayerControl.LocalPlayer, args[0]);
                        }
                        break;
                }
            }
            if (canceled)
            {
                Logger.Info("Command Canceled", "ChatCommand");
                __instance.freeChatField.textArea.Clear();
                __instance.freeChatField.textArea.SetText(cancelVal);
            }
            return !canceled;
        }
        public static void SendCustomChat(string SendName, string command, string name, PlayerControl sender = null)
        {
            Logger.Info($"SendCustomChat SendName: {SendName}, command: {command}, name: {name} sender: {sender?.name}", "SendCustomChat");

            if (sender == null)
                sender = PlayerControl.LocalPlayer;

            const int MaxLength = 320;
            const int MaxLines = 13;


            if (command.Length <= MaxLength &&
                (command.Split("\n")?.Count() ?? 0) <= MaxLines)
            {
                SendChunk(SendName, command, name, sender);
                return;
            }

            foreach (var chunk in SplitChatTextPreserveFormatting(command, MaxLength, MaxLines))
            {
                if (!string.IsNullOrWhiteSpace(chunk))
                    SendChunk(SendName, chunk, name, sender);
            }
        }

        private static IEnumerable<string> SplitChatTextPreserveFormatting(
            string text, int maxLength, int maxLines)
        {
            var lines = text.Split("\n");
            var activeTags = new List<(string Name, string Tag)>();

            var chunkLines = new List<string>();
            List<(string Name, string Tag)> chunkStartTags = null;

            foreach (var line in lines)
            {
                var lineStartTags = new List<(string Name, string Tag)>(activeTags);
                var nextActiveTags = UpdateActiveTags(activeTags, line);

                if (chunkLines.Count == 0)
                {
                    chunkStartTags = lineStartTags;
                }

                string candidateBody = string.Join("\n", chunkLines.Append(line));
                string candidateText =
                    BuildOpeningTags(chunkStartTags) +
                    candidateBody +
                    BuildClosingTags(nextActiveTags);

                bool exceeds =
                    chunkLines.Count > 0 &&
                    (candidateText.Length > maxLength ||
                     chunkLines.Count + 1 > maxLines);

                if (exceeds)
                {
                    var previousActiveTags = activeTags;
                    string previousBody = string.Join("\n", chunkLines);

                    yield return
                        BuildOpeningTags(chunkStartTags) +
                        previousBody +
                        BuildClosingTags(previousActiveTags);

                    chunkLines.Clear();
                    chunkStartTags = lineStartTags;
                }

                chunkLines.Add(line);
                activeTags = nextActiveTags;
            }

            if (chunkLines.Count > 0)
            {
                yield return
                    BuildOpeningTags(chunkStartTags) +
                    string.Join("\n", chunkLines) +
                    BuildClosingTags(activeTags);
            }
        }

        private static List<(string Name, string Tag)> UpdateActiveTags(
            List<(string Name, string Tag)> activeTags,
            string line)
        {
            var result = new List<(string Name, string Tag)>(activeTags);

            foreach (Match match in Regex.Matches(line, @"<(/?)([A-Za-z][A-Za-z0-9_-]*)(?:\s*[^>]*)?>"))
            {
                string name = match.Groups[2].Value.ToLowerInvariant();


                if (match.Value.EndsWith("/>") ||
                    name is "br" or "brk" or "sprite" or "quad" or "space")
                    continue;

                if (match.Groups[1].Success && match.Groups[1].Value == "/")
                {
                    for (int i = result.Count - 1; i >= 0; i--)
                    {
                        if (result[i].Name == name)
                        {
                            result.RemoveAt(i);
                            break;
                        }
                    }
                }
                else
                {
                    result.Add((name, match.Value));
                }
            }

            return result;
        }

        private static string BuildOpeningTags(List<(string Name, string Tag)> tags)
            => string.Concat(tags.Select(x => x.Tag));

        private static string BuildClosingTags(List<(string Name, string Tag)> tags)
            => string.Concat(tags.AsEnumerable().Reverse().Select(x => $"</{x.Name}>"));

        private static void SendChunk(string SendName, string text, string name, PlayerControl sender)
        {
            var crs = CustomRpcSender.Create("AllSend");

            crs.AutoStartRpc(sender.NetId, (byte)RpcCalls.SetName)
                .Write(sender.Data.NetId)
                .Write(SendName)
                .EndRpc()
                .AutoStartRpc(sender.NetId, (byte)RpcCalls.SendChat)
                .Write(text)
                .EndRpc()
                .AutoStartRpc(sender.NetId, (byte)RpcCalls.SetName)
                .Write(sender.Data.NetId)
                .Write(ChatUpdatePatch.PublicName(sender, name))
                .EndRpc()
                .SendMessage();
            NameResync.Request(sender.PlayerId);

            sender.SetName(SendName);
            DestroyableSingleton<HudManager>.Instance.Chat.AddChat(sender, text);
            sender.SetName(name);
        }

#if DEBUG
        private static void SelectRolesCommand(string[] args)
        {
            if (!DebugModeManager.IsDebugMode)
            {
                // Debugモードでない時はコマンドを無視する
                return;
            }
            if (!GameStates.IsLobby)
            {
                Utils.SendMessageAutoSplit(GetString("Message.SelectRolesLobbyOnly"), true);
                return;
            }

            if (args.Length >= 2 && String.Compare(args[1], "clear", true) == 0)
            {
                Modules.SelectRoles.Clear();
                Utils.SendMessageAutoSplit(GetString("Message.SelectRolesCleared"), true);
                return;
            }
            if (args.Length < 3)
            {
                Utils.SendMessageAutoSplit(GetString("Message.SelectRolesUsage"), true);
                return;
            }

            var roleArg = args[^1];
            var nameArg = string.Join(" ", args[1..^1]);

            var target = Main.AllPlayerControls.FirstOrDefault(pc =>
                String.Compare(pc?.Data?.PlayerName, nameArg, true) == 0);
            target ??= Main.AllPlayerControls.FirstOrDefault(pc =>
                pc?.Data?.PlayerName?.Contains(nameArg, StringComparison.OrdinalIgnoreCase) == true);
            if (target == null)
            {
                Utils.SendMessageAutoSplit(string.Format(GetString("Message.SelectRolesNoPlayer"), nameArg), true);
                return;
            }

            if (!TryGetRoleByName(roleArg, out var role))
            {
                Utils.SendMessageAutoSplit(string.Format(GetString("Message.SelectRolesNoRole"), roleArg), true);
                return;
            }
            if (role.IsAddOn() || role is CustomRoles.GM)
            {
                Utils.SendMessageAutoSplit(string.Format(GetString("Message.SelectRolesNotMainRole"), Utils.GetRoleName(role)), true);
                return;
            }

            Modules.SelectRoles.Set(target.PlayerId, role);
            Utils.SendMessageAutoSplit(string.Format(GetString("Message.SelectRolesSet"),
                target.Data.PlayerName, Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))), true);
        }
#endif
        public static bool TryGetRoleByName(string input, out CustomRoles role)
        {
            InitRoleCommands();
            foreach (var r in roleCommands)
            {
                if ((int)r.Key < 0) continue;

                if (SameRoleName(input, r.Key.ToString()) || SameRoleName(input, r.Value))
                {
                    role = r.Key;
                    return true;
                }
            }
            role = CustomRoles.NotAssigned;
            return false;
        }
        public static void GetRolesInfo(string role, byte PlayerId = byte.MaxValue)
        {
            InitRoleCommands();

            // 役職名が空(/hr だけ)だと、名前が空の役職(HASFox など)に当たって止まっていた
            if (string.IsNullOrWhiteSpace(role))
            {
                Utils.SendMessageAutoSplit(GetString("Message.HelpRoleNone"), true, sendTo: PlayerId);
                return;
            }

            foreach (var r in roleCommands)
            {
                // 区切り(== マッドメイト == など)は役職ではない。役職名を引くと null になって止まり、
                // そこから後ろ(インポスター以外)の役職が全部見つからなくなっていた
                if ((int)r.Key < 0) continue;
                var roleName = r.Key.ToString();
                var roleShort = r.Value;

                if (SameRoleName(role, roleName) || SameRoleName(role, roleShort)
                    || SameRoleName(role, Utils.GetRoleName(r.Key).RemoveHtmlTags()))
                {
                    Utils.ShowRoleInfoLong(r.Key, PlayerId);
                    return;
                }
            }
            Utils.SendMessageAutoSplit(RoleNotFoundText(role), true, sendTo: PlayerId);
        }
        private static void InitRoleCommands()
        {
            // 初回のみ処理
            if (roleCommands == null)
            {
#pragma warning disable IDE0028  // Dictionary初期化の簡素化をしない
                roleCommands = new Dictionary<CustomRoles, string>();

                // GM
                roleCommands.Add(CustomRoles.GM, "ゲームマスター");

                // Impostor役職
                roleCommands.Add((CustomRoles)(-1), $"== {GetString("Impostor")} ==");  // 区切り用
                ConcatCommands(CustomRoleTypes.Impostor);

                // Madmate役職
                roleCommands.Add((CustomRoles)(-2), $"== {GetString("Madmate")} ==");  // 区切り用
                ConcatCommands(CustomRoleTypes.Madmate);
                roleCommands.Add(CustomRoles.SKMadmate, "サイドキックマッドメイト");

                // Crewmate役職
                roleCommands.Add((CustomRoles)(-3), $"== {GetString("Crewmate")} ==");  // 区切り用
                ConcatCommands(CustomRoleTypes.Crewmate);

                // Neutral役職
                roleCommands.Add((CustomRoles)(-4), $"== {GetString("Neutral")} ==");  // 区切り用
                ConcatCommands(CustomRoleTypes.Neutral);

                // ユニット役職
                roleCommands.Add((CustomRoles)(-7), $"== {GetString("UnitRoles")} ==");  // 区切り用
                ConcatCommands(CustomRoleTypes.Unit);

                // 属性
                roleCommands.Add((CustomRoles)(-5), $"== {GetString("Addons")} ==");  // 区切り用
                roleCommands.Add(CustomRoles.LastImpostor, "ラストインポスター");
                roleCommands.Add(CustomRoles.Lovers, "ラバーズ");
                roleCommands.Add(CustomRoles.DoroLovers, "ドロドロラバーズ");
                roleCommands.Add(CustomRoles.Workhorse, "ワークホース");
                roleCommands.Add(CustomRoles.AddWatch, "ウォッチング");
                roleCommands.Add(CustomRoles.Sunglasses, "サングラス");
                roleCommands.Add(CustomRoles.AddLight, "ライティング");
                roleCommands.Add(CustomRoles.AddSeer, "シーイング");
                roleCommands.Add(CustomRoles.Autopsy, "オートプシー");
                roleCommands.Add(CustomRoles.Clumsy, "クラムシー");
                roleCommands.Add(CustomRoles.Revenger, "リベンジャー");
                roleCommands.Add(CustomRoles.Management, "マネジメント");
                roleCommands.Add(CustomRoles.InfoPoor, "インフォプアー");
                roleCommands.Add(CustomRoles.Sending, "センディング");
                roleCommands.Add(CustomRoles.TieBreaker, "タイブレーカー");
                roleCommands.Add(CustomRoles.NonReport, "ノンレポート");
                roleCommands.Add(CustomRoles.Explode, "エクスプロード");
                roleCommands.Add(CustomRoles.Loyalty, "ロイヤルティ");
                roleCommands.Add(CustomRoles.PlusVote, "プラスボート");
                roleCommands.Add(CustomRoles.Guarding, "ガーディング");
                roleCommands.Add(CustomRoles.AddBait, "ベイティング");
                roleCommands.Add(CustomRoles.Refusing, "リフュージング");
                roleCommands.Add(CustomRoles.Revealer, "リヴェラー");
                roleCommands.Add(CustomRoles.Infinity, "インフィニティ");

                // HAS
                roleCommands.Add((CustomRoles)(-6), $"== {GetString("HideAndSeek")} ==");  // 区切り用
                roleCommands.Add(CustomRoles.HASFox, "hfo");
                roleCommands.Add(CustomRoles.HASTroll, "htr");
#pragma warning restore IDE0028
            }
        }
        private static void ConcatCommands(CustomRoleTypes roleType)
        {
            var roles = CustomRoleManager.AllRolesInfo.Values.Where(role => role.CustomRoleType == roleType);
            foreach (var role in roles)
            {
                //roleCommands[role.RoleName] = role.RoleName.ToString();
                if (role.ChatCommand is null) continue;

                roleCommands[role.RoleName] = role.ChatCommand;
            }
        }
        /// <summary>コマンドに /cmd が付いていないとき、送った本人にだけ使い方を教える</summary>
        private static void SendCommandFailedMessage(PlayerControl player)
        {
            if (player == null) return;
            var message = GetString("Error.CommandFailed");


            if (player.AmOwner)
            {
                HudManager.Instance?.Chat?.AddChat(player, message);
                return;
            }
            if (!AmongUsClient.Instance.AmHost) return;
            Utils.SendMessageAutoSplit(message, true, sendTo: player.PlayerId);
        }
        public static void OnReceiveChat(PlayerControl player, string text)
        {
            if (player != null)
            {
                var tag = !player.Data.IsDead ? "SendChatAlive" : "SendChatDead";
                VoiceReader.Read(text, Palette.GetColorName(player.Data.DefaultOutfit.ColorId), tag);
            }

            if (!AmongUsClient.Instance.AmHost) return;

            // ニムロッド会議中
            if (Nimrod.IsExecutionMeeting() || MadNimrod.IsExecutionMeeting())
            {
                if (text.Length > 0)
                {
                    Utils.SendMessageAutoSplit(GetString("Message.NowNimrodMeeting"),
                        true, $"<color={Utils.GetRoleColorCode(CustomRoles.Nimrod)}>{GetString("IsNimrodMeetingTitle")}</color>");
                }
            }

            string[] args = SplitCommand(text.Trim());
            string subArgs = "";

            // /cmd は有っても無くてもよい(付けると本編のサーバーがホストにしか届けないので他の人に見えない)
            bool viaCmd = args.Length > 1 && args[0].Equals("/cmd", StringComparison.OrdinalIgnoreCase);
            zeroViaCmd = viaCmd;
            if (viaCmd)
            {
                args = args.Skip(1).ToArray();
                if (args[0].StartsWith("/") is false) args[0] = $"/{args[0]}";
            }
            if (!args[0].StartsWith("/")) return;
            args = NormalizeArgs(args);
            if (args.Length == 1 && args[0].ToLower() is "/h" or "/help")
            {
                Utils.ShowPlayerHelp(player.PlayerId);
                return;
            }
            // モデレーター用のコマンド(/kick /ban /say /end /mf /fm /start /cs /bo)
            if (Modules.Moderator.TryHandleCommand(player, args)) return;
            // ゲストが使えるコマンドのオン/オフ(ホストの設定でオフのものは使えない)
            if (!player.AmOwner && !Modules.GuestCommands.IsAllowed(args[0]))
            {
                SendPrivateSystemMessage(player, $"{args[0]} は、ホストの設定で使えなくなっています。");
                return;
            }

            switch (args[0]?.ToLower())
            {
                case "/l":
                case "/lastresult":
                    Utils.ShowLastResult(player.PlayerId);
                    break;

                case "/kl":
                case "/killlog":
                    Utils.ShowKillLog(player.PlayerId);
                    break;

                case "/a":
                case "/all":
                    if (args.Length >= 2 && args[1] is "r" or "roles")
                        Utils.ShowAllRoles(player.PlayerId, Utils.ParseTeamFilter(args.Length < 3 ? "" : args[2]));
                    else ReplyAllRolesUsage(player);
                    break;

                case "/n":
                case "/now":
                    subArgs = args.Length < 2 ? "" : args[1];
                    switch (subArgs)
                    {
                        case "r":
                        case "roles":
                            Utils.ShowActiveRoles(player.PlayerId, Utils.ParseTeamFilter(args.Length < 3 ? "" : args[2]));
                            break;
                        case "v":
                        case "vanilla":
                            Utils.ShowVanillaSetting(player.PlayerId);
                            break;
                        default:
                            Utils.ShowActiveSettings(player.PlayerId, Utils.ParseTeamFilter(subArgs));
                            break;
                    }
                    break;

                case "/h":
                case "/help":
                    subArgs = args.Length < 2 ? "" : args[1];
                    switch (subArgs)
                    {
                        case "n":
                        case "now":
                            Utils.ShowActiveSettingsHelp(player.PlayerId, Utils.ParseTeamFilter(args.Length < 3 ? "" : args[2]));
                            break;

                        case "r":
                        case "roles":
                            subArgs = args.Length < 3 ? "" : args[2];
                            GetRolesInfo(subArgs, player.PlayerId);
                            break;

                        default:
                            Utils.ShowPlayerHelp(player.PlayerId, subArgs);
                            break;
                    }
                    break;

                case "/m":
                case "/myrole":
                    if (!AmongUsClient.Instance.IsGameStarted) { ReplyMyRoleLobby(player); break; }

                    Utils.ShowMyRoleInfo(player, player.PlayerId);
                    break;

                case "/t":
                case "/template":
                    if (args.Length > 1) TemplateManager.SendTemplate(args[1], player.PlayerId);
                    else Utils.SendMessageAutoSplit($"{GetString("ForExample")}:\n{args[0]} test", true, sendTo: player.PlayerId);
                    break;

                case "/vo":
                case "/voice":
                    var color = Palette.GetColorName(player.Data.DefaultOutfit.ColorId);
                    if (VoiceReader.VoiceReaderMode == null || !VoiceReader.VoiceReaderMode.GetBool())
                        Utils.SendMessageAutoSplit(string.Format(GetString("Message.VoiceNotAvailable")), true, sendTo: player.PlayerId);
                    else if (args.Length > 1 && args[1] == "n")
                        Utils.SendMessageAutoSplit(string.Format(GetString("Message.VoiceNow"), color, VoiceReader.GetVoiceName(color)), true, sendTo: player.PlayerId);
                    else if (args.Length > 1 && int.TryParse(args[1], out int voiceNo))
                    {
                        var name = VoiceReader.SetVoiceNo(color, voiceNo);
                        if (name != null && name != "")
                        {
                            Utils.SendMessageAutoSplit(string.Format(GetString("Message.VoiceChange"), color, name), true, sendTo: player.PlayerId);
                            break;
                        }
                        Utils.SendMessageAutoSplit(string.Format(GetString("Message.VoiceChangeFailed"), color), true, sendTo: player.PlayerId);
                    }
                    else
                        Utils.SendMessageAutoSplit(VoiceReader.GetVoiceIdxMsg(), true, sendTo: player.PlayerId);
                    break;

                case "/killflash":
                case "/kf":
                    Utils.SetKillFlashAfterDead(player);
                    break;

                default:
                    // TOH_Zero で足したコマンド(ChatCommandPatch.Zero.cs)
                    if (!HandleZeroGuestCommand(player, args)) ReplyUnknownCommand(player, args[0]);
                    break;
            }
        }
    }
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.Update))]
    class ChatUpdatePatch
    {
        public static bool DoBlockChat = false;
        public static void Postfix(ChatController __instance)
        {
            if (!AmongUsClient.Instance.AmHost || Main.MessagesToSend.Count < 1) return;
            if (DoBlockChat) return;
            var player = PlayerControl.LocalPlayer;
            if (player == null) return;
            // 次に送るメッセージを選ぶ(送れるものが無ければ待つ)
            var index = PickNextMessage(__instance);
            if (index < 0) return;
            (string msg, byte sendTo, string title, bool custom) = Main.MessagesToSend[index];
            Main.MessagesToSend.RemoveAt(index);
            LastServed[sendTo] = UnityEngine.Time.realtimeSinceStartup;

            if (custom)
            {
                SendCustomChat(msg, sendTo: sendTo);
                __instance.timeSinceLastMessage = 0f; // 間隔を空けるため、送った時刻を記録する
                return;
            }

            int clientId = sendTo == byte.MaxValue ? -1 : Utils.GetPlayerById(sendTo).GetClientId();
            if (sendTo != byte.MaxValue && clientId == -1)
            {
                Logger.Warn($"あて先({sendTo})の接続が無いため、個人あてのメッセージを捨てました", "ChatUpdate");
                __instance.timeSinceLastMessage = 0f;
                return;
            }
            var name = player.Data.PlayerName;
            if (clientId == -1)
            {
                player.SetName(title);
                AddChatAsAlive(player, msg);
                player.SetName(name);
            }

            if (player.Data.IsDead && GameStates.IsInGame)
            {
                SendMessageAsDeadHost(player, msg, title, sendTo);
            }
            else
            {
                var writer = CustomRpcSender.Create("MessagesToSend", SendOption.None);
                writer.StartMessage(clientId);
                writer.StartRpc(player.NetId, (byte)RpcCalls.SetName)
                    .Write(player.Data.NetId)
                    .Write(title)
                    .EndRpc();
                writer.StartRpc(player.NetId, (byte)RpcCalls.SendChat)
                    .Write(msg)
                    .EndRpc();
                writer.StartRpc(player.NetId, (byte)RpcCalls.SetName)
                    .Write(player.Data.NetId)
                    .Write(NameAfterMessage(player, sendTo, out var needResync))
                    .EndRpc();
                writer.EndMessage();
                writer.SendMessage();
                if (needResync) NameResync.Request(player.PlayerId);
            }
            __instance.timeSinceLastMessage = 0f;
        }
        public static void SendCustomChat(string SendName, PlayerControl sender = null, byte sendTo = byte.MaxValue)
        {
            Logger.Info($"sender: {sender?.name}, sendTo: {sendTo}", "SendCustomChat");
            string command = "\n\n";
            sender = PlayerControl.LocalPlayer;
            string name = sender.Data?.PlayerName;
            int clientId = sendTo == byte.MaxValue ? -1 : Utils.GetPlayerById(sendTo).GetClientId();
            if (sendTo != byte.MaxValue && clientId == -1)
            {
                Logger.Warn($"あて先({sendTo})の接続が無いため、個人あてのメッセージを捨てました", "SendCustomChat");
                return;
            }
            if (clientId == -1)
            {
                sender.SetName(SendName);
                AddChatAsAlive(sender, command);
                sender.SetName(name);
            }

            if (sender.Data.IsDead && GameStates.IsInGame)
            {
                SendMessageAsDeadHost(sender, command, SendName, sendTo);
            }
            else
            {
                var writer = CustomRpcSender.Create("CustomSend");
                writer.StartMessage(clientId);
                writer.StartRpc(sender.NetId, (byte)RpcCalls.SetName)
                    .Write(sender.Data.NetId)
                    .Write(SendName)
                    .EndRpc()
                    .StartRpc(sender.NetId, (byte)RpcCalls.SendChat)
                    .Write(command)
                    .EndRpc()
                    .StartRpc(sender.NetId, (byte)RpcCalls.SetName)
                    .Write(sender.Data.NetId)
                    .Write(NameAfterMessage(sender, sendTo, out var needResync))
                    .EndRpc()
                    .EndMessage()
                    .SendMessage();
                if (needResync) NameResync.Request(sender.PlayerId);
            }
        }
        /// <summary>
        /// システムメッセージの後にホストの名前を戻す時、全員に送る名前。
        /// マッドアンノウンに姿を変えられていれば「？？？」(本当の名前に戻すと、チャットや会議の画面で正体が分かってしまう)
        /// </summary>
        /// <summary>
        /// 個人あてのメッセージを送る間隔(秒)。会議の始めの役職説明などを一度に何十通も送ると、公式サーバーの不正対策でホストが切断される。
        /// 1 通は名前の書き換え 2 つとチャット 1 つ(まとめて 1 回で送る)
        /// </summary>
        private const float TargetedMessageInterval = 0.2f;

        /// <summary>あて先ごとの、最後にメッセージを送った時刻</summary>
        private static readonly Dictionary<byte, float> LastServed = new();
        private static readonly HashSet<byte> pickSeen = new();

        /// <summary>
        /// 次に送るメッセージを選ぶ。あて先ごとに順番を守りつつ、一番長く待っているあて先から送る
        /// (会議の始めに全員分の役職説明が並んでいても、コマンドの返事がその後ろで何十秒も待たないように)。
        /// 送れるものが無ければ -1
        /// </summary>
        private static int PickNextMessage(ChatController chat)
        {
            int best = -1;
            float bestTime = float.MaxValue;
            pickSeen.Clear();
            for (int i = 0; i < Main.MessagesToSend.Count; i++)
            {
                var to = Main.MessagesToSend[i].Item2;
                if (!pickSeen.Add(to)) continue; // 同じあて先は先頭の 1 通だけ(順番を守る)
                var canSend = to == byte.MaxValue
                    ? Main.MessageWait.Value <= chat.timeSinceLastMessage
                    : TargetedMessageInterval <= chat.timeSinceLastMessage;
                if (!canSend) continue;
                var last = LastServed.TryGetValue(to, out var t) ? t : -1f;
                if (last < bestTime)
                {
                    best = i;
                    bestTime = last;
                }
            }
            return best;
        }

        /// <summary>
        /// メッセージを送った後に戻すホストの名前。個人あてなら、その人の画面に出ている名前(マークなど付き)に直接戻すので、
        /// 全員に名前を送り直さなくてよい(前は 1 通ごとに全員へ名前を送り直していて、通信がとても多かった)
        /// </summary>
        private static string NameAfterMessage(PlayerControl host, byte sendTo, out bool needResync)
        {
            needResync = true;
            var fallback = PublicName(host, host.Data.PlayerName);
            if (sendTo == byte.MaxValue || sendTo == host.PlayerId || !GameStates.IsInGame || Main.LastNotifyNames == null) return fallback;
            if (Main.LastNotifyNames.TryGetValue((host.PlayerId, sendTo), out var shown) && !string.IsNullOrEmpty(shown))
            {
                needResync = false;
                return shown;
            }
            return fallback;
        }

        public static string PublicName(PlayerControl pc, string fallback)
            => pc != null && GameStates.IsInGame && Roles.Madmate.MadUnknown.IsDisguised(pc.PlayerId) ? "？？？" : fallback;

        private static void AddChatAsAlive(PlayerControl player, string msg)
        {
            var wasDead = player.Data.IsDead;
            if (wasDead) player.Data.IsDead = false;
            DestroyableSingleton<HudManager>.Instance.Chat.AddChat(player, msg);
            if (wasDead) player.Data.IsDead = true;
        }
        private static void SendMessageAsDeadHost(PlayerControl host, string msg, string title, byte sendTo)
        {
            var targets = sendTo == byte.MaxValue
                ? Main.AllPlayerControls.Where(pc => pc.PlayerId != host.PlayerId)
                : new[] { Utils.GetPlayerById(sendTo) };

            GameDataSerializePatch.SerializeMessageCount++;
            try
            {
                foreach (var target in targets)
                {
                    if (target == null) continue;
                    int targetClientId = target.GetClientId();
                    if (targetClientId == -1) continue;

                    var writer = CustomRpcSender.Create("DeadHostChat", SendOption.None);
                    writer.StartMessage(targetClientId);

                    if (target.IsAlive())
                    {
                        host.Data.IsDead = false;
                        writer.stream.StartMessage(1);
                        writer.stream.WritePacked(host.Data.NetId);
                        host.Data.Serialize(writer.stream, false);
                        writer.stream.EndMessage();
                    }

                    writer.StartRpc(host.NetId, (byte)RpcCalls.SetName)
                        .Write(host.Data.NetId)
                        .Write(title)
                        .EndRpc();
                    writer.StartRpc(host.NetId, (byte)RpcCalls.SendChat)
                        .Write(msg)
                        .EndRpc();
                    writer.StartRpc(host.NetId, (byte)RpcCalls.SetName)
                        .Write(host.Data.NetId)
                        .Write(PublicName(host, host.Data.PlayerName))
                        .EndRpc();

                    if (target.IsAlive())
                    {
                        host.Data.IsDead = true;
                        writer.stream.StartMessage(1);
                        writer.stream.WritePacked(host.Data.NetId);
                        host.Data.Serialize(writer.stream, false);
                        writer.stream.EndMessage();
                    }

                    writer.EndMessage();
                    writer.SendMessage();
                }
            }
            finally
            {
                GameDataSerializePatch.SerializeMessageCount--;
            }
        }
    }

    [HarmonyPatch(typeof(ChatController), nameof(ChatController.AddChat))]
    class AddChatPatch
    {
        public static bool Prefix(string chatText)
        {
            if (chatText != null && chatText.TrimStart('\n', '\r', ' ').StartsWith("/cmd")) return false;
            return true;
        }
        public static void Postfix(string chatText)
        {
            switch (chatText)
            {
                default:
                    break;
            }
            if (!AmongUsClient.Instance.AmHost) return;
        }
    }
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSendChat))]
    class RpcSendChatPatch
    {
        public static bool Prefix(PlayerControl __instance, string chatText, ref bool __result)
        {
            // Validate input
            if (string.IsNullOrWhiteSpace(chatText))
            {
                __result = false;
                return false;
            }

            // Adjust for local name line feeds (guard for nulls)
            var localName = PlayerControl.LocalPlayer != null ? PlayerControl.LocalPlayer.name : string.Empty;
            int return_count = 0;
            if (!string.IsNullOrEmpty(localName))
            {
                return_count = localName.Count(x => x == '\n');
            }
            if (!chatText.StartsWith("/cmd"))
            {
                chatText = new StringBuilder(chatText).Insert(0, "\n", return_count).ToString();
            }

            // Local echo (safe guards)
            if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmClient && DestroyableSingleton<HudManager>.Instance)
            {
                DestroyableSingleton<HudManager>.Instance.Chat.AddChat(__instance, chatText);
            }

            // Optional telemetry (guard instance)
            try
            {
                if (chatText.IndexOf("who", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var ut = DestroyableSingleton<UnityTelemetry>.Instance;
                    if (ut != null) ut.SendWho();
                }
            }
            catch { /* ignore telemetry issues */ }

            // Send chat RPC using public API
            try
            {
                var writer = AmongUsClient.Instance.StartRpcImmediately(__instance.NetId, (byte)RpcCalls.SendChat, SendOption.None, -1);
                writer.Write(chatText);
                AmongUsClient.Instance.FinishRpcImmediately(writer);
                __result = true;
            }
            catch (System.Exception ex)
            {
                Logger.Error($"RpcSendChat failed: {ex.Message}", nameof(RpcSendChatPatch));
                __result = false;
            }
            return false;
        }
    }
}