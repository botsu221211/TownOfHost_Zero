using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Hazel;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Crewmate;
using TownOfHostZero.Roles.Madmate;
using static TownOfHostZero.Translator;

namespace TownOfHostZero
{
    /// <summary>
    /// TOH_Zero で足したチャットのコマンドと、その補助の関数。
    /// 本家(TownOfHost_Y)の ChatCommandPatch.cs との差分を小さくして、本家の更新を取り込みやすくするために分けている。
    /// 本家のファイルからは、コマンドの switch の default から HandleZeroHostCommand / HandleZeroGuestCommand を呼ぶだけ
    /// </summary>
    partial class ChatCommands
    {
        /// <summary>SendChat の処理の後(例外の時も)に、ホストの /cmd 付きの状態を戻す</summary>
        public static void Finalizer() => Modules.HostPrivateCommand.End();

        /// <summary>ホストのコマンドのうち TOH_Zero で足したもの。Zero のコマンドなら true</summary>
        private static bool HandleZeroHostCommand(string[] args, ref bool canceled)
        {
            switch (args[0]?.ToLower())
            {
                case "/mf":
                    canceled = true;
                    if (GameStates.IsMeeting && MeetingHud.Instance != null)
                    {
                        Modules.Moderator.ForceEndMeeting();
                    }
                    else HudManager.Instance.Chat.AddChat(PlayerControl.LocalPlayer, "/mf は会議中だけ使えます");
                    break;

                case "/end":
                case "/廃村":
                    canceled = true;
                    if (!Modules.AutoAbort.EndAsDraw("/end"))
                        HudManager.Instance.Chat.AddChat(PlayerControl.LocalPlayer, "廃村は試合中(役職の割り当て後)だけ使えます");
                    break;

                case "/c":
                    canceled = true;
                    SendPrivateMessage(PlayerControl.LocalPlayer, args);
                    break;

                // 陣営チャット(/tc は打った人の陣営・/lc はラバーズ。/impchat /jc /rdc は /tc と同じ)
                case "/tc": case "/teamchat": case "/impchat":
                case "/lc": case "/loverschat":
                case "/jc": case "/jackalchat":
                case "/rdc": case "/reindeerchat":
                    canceled = true;
                    if (Modules.TeamChat.TryGetTeam(args[0], out var hostTeam))
                        Modules.TeamChat.Command(PlayerControl.LocalPlayer, args, hostTeam);
                    break;

                // 準備OK(/ready)。全員そろうと自動で開始
                case "/ready":
                case "/rd":
                    canceled = true;
                    Modules.ReadyCheck.Toggle(PlayerControl.LocalPlayer);
                    break;

                // ロビー鬼ごっこ
                case "/oni":
                case "/鬼ごっこ":
                    canceled = true;
                    Modules.LobbyTag.Command(PlayerControl.LocalPlayer, args);
                    break;

                // ロビーの残り時間(/timer)
                case "/timer":
                case "/tm":
                    canceled = true;
                    ShowLobbyTimer(PlayerControl.LocalPlayer);
                    break;

                // ゼウスの天罰の役職の指定(会議中)
                case "/zeus":
                case "/zs":
                    canceled = true;
                    Roles.Neutral.Zeus.Command(PlayerControl.LocalPlayer, args);
                    break;

                // 役職図鑑(/rc ・ /roles collection)
                case "/rc":
                case "/rolecollection":
                case "/rolescollection":
                    canceled = true;
                    Modules.RoleCollection.Show(PlayerControl.LocalPlayer, args.Length > 1 ? args[1] : "");
                    break;
                case "/roles" when args.Length > 1 && args[1].ToLower() == "collection":
                    canceled = true;
                    Modules.RoleCollection.Show(PlayerControl.LocalPlayer, args.Length > 2 ? args[2] : "");
                    break;

                // 称号(/award)
                case "/award":
                case "/awards":
                case "/aw":
                    canceled = true;
                    Modules.Awards.Show(PlayerControl.LocalPlayer);
                    break;

                // 統計(/stats)
                case "/stats":
                case "/stat":
                case "/統計":
                case "/st":
                    canceled = true;
                    Modules.PlayerStats.Show(PlayerControl.LocalPlayer);
                    break;

                // 成績カード(/me)
                case "/me":
                case "/成績":
                    canceled = true;
                    Modules.PlayerStats.ShowCard(PlayerControl.LocalPlayer);
                    break;

                // 役職ごとの勝率(/rb)・死んだ人の役職早見(/gh)
                case "/rb":
                case "/rolebalance":
                case "/バランス":
                    canceled = true;
                    Modules.RoleBalance.Show(PlayerControl.LocalPlayer, args.Length > 1 ? args[1] : "");
                    break;
                case "/gh":
                case "/ghost":
                case "/霊界":
                    canceled = true;
                    Modules.GhostList.Show(PlayerControl.LocalPlayer);
                    break;

                // 陣営ごとの勝率(/ts)
                case "/teamstats":
                case "/陣営統計":
                case "/ts":
                    canceled = true;
                    Modules.TeamStats.Show(PlayerControl.LocalPlayer);
                    break;

                // Discord へのバグ報告(ホスト・モデレーター)
                case "/report":
                case "/rp":
                    canceled = true;
                    Modules.BugReport.Command(PlayerControl.LocalPlayer, args);
                    break;

                // はじめての人向けの案内
                case "/guide":
                case "/はじめて":
                case "/g":
                    canceled = true;
                    Modules.BeginnerGuide.Show(PlayerControl.LocalPlayer);
                    break;

                // やることカード (自分の役職の勝ち方・ボタン・気をつけること)
                case "/card":
                case "/mc":
                case "/やること":
                    canceled = true;
                    Modules.RoleCard.Show(PlayerControl.LocalPlayer);
                    break;

                // 陣営の希望(/hp)
                case "/hp":
                case "/hope":
                    canceled = true;
                    Modules.TeamHope.Command(PlayerControl.LocalPlayer, args);
                    break;

                // 確定役職(/force 役職名 でオン・もう一度でオフ)
                case "/force":
                case "/fc":
                    canceled = true;
                    Modules.ForcedRoles.Command(PlayerControl.LocalPlayer, args);
                    break;

                // ロビー投票(/map /gr で一覧 → /select で候補 → /vote で投票 → /ve で締め切り)
                case "/map":
                    canceled = true;
                    Modules.LobbyVote.ShowMaps(PlayerControl.LocalPlayer);
                    break;
                case "/gamerule":
                case "/gr":
                    canceled = true;
                    Modules.LobbyVote.ShowRules(PlayerControl.LocalPlayer);
                    break;
                case "/select":
                case "/sl":
                    canceled = true;
                    Modules.LobbyVote.Select(PlayerControl.LocalPlayer, args);
                    break;
                case "/vote":
                case "/vt":
                    canceled = true;
                    Modules.LobbyVote.Vote(PlayerControl.LocalPlayer, args);
                    break;
                case "/ve":
                    canceled = true;
                    Modules.LobbyVote.End(PlayerControl.LocalPlayer);
                    break;

                // CO(/co 役職名)・CO の一覧(/cl)
                case "/co":
                    canceled = true;
                    Modules.CoCommand.HandleCo(PlayerControl.LocalPlayer, args);
                    break;
                case "/cl":
                case "/colist":
                    canceled = true;
                    Modules.CoCommand.HandleList(PlayerControl.LocalPlayer);
                    break;

                // モデレーターの追加・解除(/mod)と、ホストも使えるモデレーター用コマンド
                case "/mod":
                case "/kick":
                case "/ban":
                case "/fm":
                case "/ms":
                case "/start":
                case "/cs":
                case "/kill":
                    canceled = true;
                    Modules.Moderator.TryHandleCommand(PlayerControl.LocalPlayer, args);
                    break;

                // 死んだ人を生き返らせる(ホストだけ・テスト用)
                case "/revive":
                case "/rv":
                    canceled = true;
                    Modules.Revive.Command(PlayerControl.LocalPlayer, args);
                    break;


                default:
                    return false;
            }
            return true;
        }

        /// <summary>今受け取ったコマンドが /cmd 付き(ホストにしか届いていない)か</summary>
        private static bool zeroViaCmd;

        /// <summary>ゲストのコマンドのうち TOH_Zero で足したもの。Zero のコマンドなら true</summary>
        private static bool HandleZeroGuestCommand(PlayerControl player, string[] args)
        {
            switch (args[0]?.ToLower())
            {
                case "/c":
                    SendPrivateMessage(player, args);
                    WarnVisibleText(player, args, "/cmd c 色 内容", "<color=#ff9ad5>【秘匿メッセージ】</color>");
                    break;

                case "/tc": case "/teamchat": case "/impchat":
                case "/lc": case "/loverschat":
                case "/jc": case "/jackalchat":
                case "/rdc": case "/reindeerchat":
                    if (Modules.TeamChat.TryGetTeam(args[0], out var team))
                        Modules.TeamChat.Command(player, args, team);
                    // /cmd を付けずに打つと、文が全員のチャットに出てしまう (ホストでは止められない) ので本人に知らせる
                    WarnVisibleText(player, args, $"/cmd {args[0].TrimStart('/')} 内容", Utils.ColorString(Palette.CrewmateBlue, "【陣営チャット】"));
                    break;

                case "/timer":
                case "/tm":
                    ShowLobbyTimer(player);
                    break;

                case "/ready":
                case "/rd":
                    Modules.ReadyCheck.Toggle(player);
                    break;

                case "/oni":
                case "/鬼ごっこ":
                    Modules.LobbyTag.Command(player, args);
                    break;

                // ゼウスの天罰の役職の指定(会議中)
                case "/zeus":
                case "/zs":
                    Roles.Neutral.Zeus.Command(player, args);
                    break;

                // 役職図鑑(/rc ・ /roles collection)
                case "/rc":
                case "/rolecollection":
                case "/rolescollection":
                    Modules.RoleCollection.Show(player, args.Length > 1 ? args[1] : "");
                    break;
                case "/roles" when args.Length > 1 && args[1].ToLower() == "collection":
                    Modules.RoleCollection.Show(player, args.Length > 2 ? args[2] : "");
                    break;

                // 称号(/award)
                case "/award":
                case "/awards":
                case "/aw":
                    Modules.Awards.Show(player);
                    break;

                // 統計(/stats)
                case "/stats":
                case "/stat":
                case "/統計":
                case "/st":
                    Modules.PlayerStats.Show(player);
                    break;

                // 成績カード(/me)
                case "/me":
                case "/成績":
                    Modules.PlayerStats.ShowCard(player);
                    break;

                // 役職ごとの勝率(/rb)・死んだ人の役職早見(/gh)
                case "/rb":
                case "/rolebalance":
                case "/バランス":
                    Modules.RoleBalance.Show(player, args.Length > 1 ? args[1] : "");
                    break;
                case "/gh":
                case "/ghost":
                case "/霊界":
                    Modules.GhostList.Show(player);
                    break;

                // 陣営ごとの勝率(/ts)
                case "/teamstats":
                case "/陣営統計":
                case "/ts":
                    Modules.TeamStats.Show(player);
                    break;

                // Discord へのバグ報告(モデレーターだけ。ほかの人には断りの返事)
                case "/report":
                case "/rp":
                    Modules.BugReport.Command(player, args);
                    break;

                // はじめての人向けの案内
                case "/guide":
                case "/はじめて":
                case "/g":
                    Modules.BeginnerGuide.Show(player);
                    break;

                // やることカード
                case "/card":
                case "/mc":
                case "/やること":
                    Modules.RoleCard.Show(player);
                    break;

                // 陣営の希望(/hp)
                case "/hp":
                case "/hope":
                    Modules.TeamHope.Command(player, args);
                    break;

                // ロビー投票(ゲストは /vote 番号 だけ。締め切りはホストのみ)
                case "/vote":
                case "/vt":
                    Modules.LobbyVote.Vote(player, args);
                    break;

                case "/rename":
                case "/rn":
                    // ホスト自身の /rename はホスト用の処理(ニックネーム)を使う
                    if (!player.AmOwner) Modules.GuestCommands.Rename(player, args);
                    break;

                case "/co":
                    Modules.CoCommand.HandleCo(player, args);
                    break;
                case "/cl":
                case "/colist":
                    Modules.CoCommand.HandleList(player);
                    break;

                case "/add":
                case "/追加":
                    Modules.DesignatedMix.TryPick(player, string.Join(" ", args.Skip(1)));
                    break;


                default:
                    return false;
            }
            return true;
        }

        /// <summary>/cmd を付けずに秘密の文を打った人に、全員に見えていることを知らせる</summary>
        private static void WarnVisibleText(PlayerControl player, string[] args, string usage, string title)
        {
            if (zeroViaCmd || player.AmOwner || args.Length < 2) return;
            Utils.SendMessageAutoSplit($"今の文は、ほかの人のチャットにも見えています。\n見せずに送るには「{usage}」と打ってください。", true, title, player.PlayerId);
        }

        private static void ReplyMyRoleLobby(PlayerControl player)
            => SendPrivateSystemMessage(player, "/m は試合中だけ使えます。\n役職の説明は <color=yellow>/h r 役職名</color> で見られます。");
        private static void ReplyAllRolesUsage(PlayerControl player)
            => SendPrivateSystemMessage(player, "使い方: <color=yellow>/a r</color> で全部の役職\n<color=yellow>/a r i</color> のように陣営(I M C N U A)で絞り込めます。");

        /// <summary>打ち間違いの時に候補に出すコマンド (よく使うものだけ)</summary>
        private static readonly string[] SuggestCommands =
        {
            "/help", "/now", "/myrole", "/lastresult", "/killlog", "/template", "/voice", "/killflash", "/guide", "/card",
            "/ready", "/timer", "/rename", "/add", "/vote", "/award", "/stats", "/teamstats", "/hope", "/zeus", "/colist", "/ghost", "/rb",
        };

        /// <summary>知らないコマンドを打った人にだけ知らせる。「/ω\」のような顔文字には返事をしない</summary>
        private static void ReplyUnknownCommand(PlayerControl player, string cmd)
        {
            if (player == null || cmd == null || !Regex.IsMatch(cmd, @"^/[a-zA-Zぁ-んァ-ヶー一-龠]{1,20}$")) return;
            var key = cmd.ToLowerInvariant();
            var near = SuggestCommands.Select(c => (c, d: EditDistance(key, c))).Where(x => x.d <= (key.Length <= 4 ? 1 : 2))
                .OrderBy(x => x.d).Select(x => x.c).Take(2).ToArray();
            SendPrivateSystemMessage(player, $"使えるコマンドに {cmd} はありません。"
                + (near.Length > 0 ? $"\nもしかして: <color=yellow>{string.Join(" ・ ", near)}</color>" : "")
                + "\n<color=yellow>/h</color> でコマンドの一覧が見られます。");
        }

        /// <summary>役職が見つからない時の文。名前が近い役職があれば 3 つまで出す(addons=false なら属性は出さない)</summary>
        public static string RoleNotFoundText(string input, bool addons = true)
        {
            input = (input ?? "").Trim().Replace("<", "＜").Replace(">", "＞");
            if (input.Length > 20) input = input[..20] + "…";
            var text = $"「{input}」という役職が見つかりません。";
            var key = RoleNameKey(input);
            if (key.Length < 2) return text;
            InitRoleCommands();
            var near = new List<(string name, int score)>();
            foreach (var r in roleCommands.Keys)
            {
                if ((int)r < 0 || Modules.JokeRoles.IsRetired(r) || (!addons && r.IsAddOn())) continue;
                var name = Utils.GetRoleName(r).RemoveHtmlTags();
                var k = RoleNameKey(name);
                if (k == "") continue;
                // 名前の一部だけ打った時は一番近い扱い。それ以外は、打ち間違いが 3 文字に 1 つまで
                int score = k.Contains(key) ? 0 : EditDistance(key, k);
                if (score <= System.Math.Max(1, key.Length / 3)) near.Add((name, score));
            }
            var names = near.OrderBy(x => x.score).ThenBy(x => x.name.Length).Select(x => x.name).Distinct().Take(3).ToArray();
            return names.Length == 0 ? text : $"{text}\nもしかして: <color=yellow>{string.Join(" ・ ", names)}</color>";
        }

        /// <summary>何文字直せば同じになるか(足す・消す・変える)</summary>
        private static int EditDistance(string a, string b)
        {
            var row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int diag = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int up = row[j];
                    row[j] = System.Math.Min(System.Math.Min(row[j] + 1, row[j - 1] + 1), diag + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diag = up;
                }
            }
            return row[b.Length];
        }

        /// <summary>
        /// 役職名を比べるための形にする (TOH_Zero)。ひらがな→カタカナ・全角英数→半角・空白を消す・大文字小文字をそろえる
        /// (スマホでは「べ(ひらがな)スティー」のように打ちやすく、見た目が同じでも見つからなかった)
        /// </summary>
        public static string RoleNameKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Normalize(System.Text.NormalizationForm.FormKC); // 全角英数・半角カナなどをそろえる
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                if (char.IsWhiteSpace(c)) continue;
                // ひらがな(ぁ〜ゖ)はカタカナに
                sb.Append(c >= '\u3041' && c <= '\u3096' ? (char)(c + 0x60) : c);
            }
            return sb.ToString().ToLowerInvariant();
        }
        private static bool SameRoleName(string a, string b) => RoleNameKey(a) == RoleNameKey(b);

        /// <summary>役職名(日本語のコマンド名・英語名・表示名)から役職を探す。見つからなければ null</summary>
        public static CustomRoles? FindRoleByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            InitRoleCommands();
            foreach (var r in roleCommands)
            {
                if ((int)r.Key < 0) continue; // 区切り
                if (SameRoleName(name, r.Key.ToString()) || SameRoleName(name, r.Value)
                    || SameRoleName(name, Utils.GetRoleName(r.Key)))
                    return r.Key;
            }
            return null;
        }

        /// <summary>
        /// 個人秘匿メッセージ: 会議中・ロビー待機中に「/cmd c 色 内容」で指定した色のプレイヤーにだけ文章を届ける
        /// args[0] は "/c"、args[1] が色、args[2..] が本文
        /// </summary>
        private static void SendPrivateMessage(PlayerControl sender, string[] args)
        {
            if (!AmongUsClient.Instance.AmHost || sender == null) return;

            if (!GameStates.IsMeeting && !GameStates.IsLobby)
            {
                SendPrivateSystemMessage(sender, GetString("PrivateMessage.OnlyMeeting"));
                return;
            }
            // 霊界の人は送れない・霊界の人には送れない(ロビーでは全員生存扱い)
            // ただしホストとモデレーターは霊界からでも送れる(霊界の人にも送れる)
            var privileged = Modules.Moderator.CanGhostWhisper(sender);
            if (!sender.IsAlive() && !privileged)
            {
                SendPrivateSystemMessage(sender, GetString("PrivateMessage.DeadCannotSend"));
                return;
            }
            if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args.Skip(2))))
            {
                SendPrivateSystemMessage(sender, GetString("PrivateMessage.Usage"));
                return;
            }

            var colorArg = args[1];
            var target = FindPlayerByColorName(colorArg);
            if (target == null)
            {
                SendPrivateSystemMessage(sender, string.Format(GetString("PrivateMessage.NotFound"), colorArg));
                return;
            }
            if (target.PlayerId == sender.PlayerId)
            {
                SendPrivateSystemMessage(sender, GetString("PrivateMessage.CannotSendSelf"));
                return;
            }
            if (!target.IsAlive() && !privileged)
            {
                SendPrivateSystemMessage(sender, string.Format(GetString("PrivateMessage.TargetDead"), ColoredPlayerName(target)));
                return;
            }

            // リッチテキストタグで表示を偽装されないよう < > を無効化
            var body = string.Join(" ", args.Skip(2)).Replace("<", "＜").Replace(">", "＞");

            // 内容はログに残さない(秘匿のため)
            Logger.Info($"PrivateMessage {sender.PlayerId} -> {target.PlayerId}", "PrivateMessage");

            // フライドポテトは送り主の名前が「フライドポテト」になる
            var senderName = Roles.Crewmate.FriedPotato.HidesNameInWhisper(sender) ? Roles.Crewmate.FriedPotato.WhisperName : ColoredPlayerName(sender);
            var title = $"<color=#ff9ad5>{string.Format(GetString("PrivateMessage.Title"), senderName)}</color>";
            SendPrivateSystemMessage(target, body, title);
            SendPrivateSystemMessage(sender, string.Format(GetString("PrivateMessage.Sent"), ColoredPlayerName(target)) + "\n" + body);
            // 覚醒したマインドリーダーには中身が見える
            Roles.Crewmate.MindReader.OnPrivateMessage(sender, target, senderName, ColoredPlayerName(target), body);
        }
        /// <summary>/timer: ロビーが閉じるまでの残り時間を、打った人にだけ出す(誰でも使える)</summary>
        private static void ShowLobbyTimer(PlayerControl player)
        {
            if (!AmongUsClient.Instance.AmHost || player == null) return;
            var text = GameStartManagerPatch.LobbyTimeLeftText()
                ?? (GameStates.IsLobby ? "ローカルの部屋には時間の制限がありません。" : "/timer はロビーでだけ使えます。");
            SendPrivateSystemMessage(player, text, "<color=#7fd4ff>【ロビーの残り時間】</color>");
        }
        /// <summary>指定したプレイヤーだけに届くシステムメッセージ(ホスト本人宛ての場合は自分のチャット欄に表示)</summary>
        private static void SendPrivateSystemMessage(PlayerControl to, string text, string title = "")
        {
            if (to == null) return;
            if (to.AmOwner)
            {
                var titleText = title == "" ? $"<color=#aaaaff>{GetString("DefaultSystemMessageTitle")}</color>" : title;
                HudManager.Instance?.Chat?.AddChat(to, $"<align=left>{titleText}\n{text}</align>");
                return;
            }
            Utils.SendMessageAutoSplit(text, true, title, sendTo: to.PlayerId);
        }
        /// <summary>色の別名(日本語・ひらがな・カタカナ)→ 英語名</summary>
        private static readonly Dictionary<string, string> ColorAliases = new()
        {
            ["赤"] = "red", ["あか"] = "red", ["レッド"] = "red",
            ["青"] = "blue", ["あお"] = "blue", ["ブルー"] = "blue",
            ["緑"] = "green", ["みどり"] = "green", ["グリーン"] = "green",
            ["ピンク"] = "pink", ["桃"] = "pink", ["もも"] = "pink",
            ["オレンジ"] = "orange", ["橙"] = "orange", ["だいだい"] = "orange",
            ["黄"] = "yellow", ["黄色"] = "yellow", ["き"] = "yellow", ["きいろ"] = "yellow", ["イエロー"] = "yellow",
            ["黒"] = "black", ["くろ"] = "black", ["ブラック"] = "black",
            ["白"] = "white", ["しろ"] = "white", ["ホワイト"] = "white",
            ["紫"] = "purple", ["むらさき"] = "purple", ["パープル"] = "purple",
            ["茶"] = "brown", ["茶色"] = "brown", ["ちゃいろ"] = "brown", ["ブラウン"] = "brown",
            ["水"] = "cyan", ["水色"] = "cyan", ["みず"] = "cyan", ["みずいろ"] = "cyan", ["シアン"] = "cyan",
            ["黄緑"] = "lime", ["きみどり"] = "lime", ["ライム"] = "lime",
            ["マルーン"] = "maroon", ["えんじ"] = "maroon", ["臙脂"] = "maroon",
            ["ローズ"] = "rose", ["薔薇"] = "rose", ["ばら"] = "rose",
            ["バナナ"] = "banana",
            ["灰"] = "gray", ["灰色"] = "gray", ["はいいろ"] = "gray", ["グレー"] = "gray", ["グレイ"] = "gray",
            ["タン"] = "tan", ["肌"] = "tan", ["はだ"] = "tan",
            ["コーラル"] = "coral", ["珊瑚"] = "coral", ["さんご"] = "coral",
        };

        /// <summary>色名(日本語/英語どちらでも可)から、その色のプレイヤーを探す</summary>
        public static PlayerControl FindPlayerByColorName(string colorName)
        {
            if (string.IsNullOrWhiteSpace(colorName)) return null;
            var key = colorName.Trim().ToLower();
            if (ColorAliases.TryGetValue(key, out var aliasEnglish)) key = aliasEnglish;
            foreach (var pc in Main.AllPlayerControls)
            {
                if (pc?.Data == null) continue;
                var colorId = pc.Data.DefaultOutfit.ColorId;
                if (colorId < 0 || colorId >= Palette.ColorNames.Length) continue;
                var localized = Palette.GetColorName(colorId)?.Trim().ToLower();
                var english = Palette.ColorNames[colorId].ToString().Replace("Color", "").ToLower();
                if (key == localized || key == english) return pc;
            }
            return null;
        }
        private static string ColoredPlayerName(PlayerControl pc)
        {
            var colorId = pc.Data.DefaultOutfit.ColorId;
            var color = colorId >= 0 && colorId < Palette.PlayerColors.Length ? Palette.PlayerColors[colorId] : (UnityEngine.Color32)UnityEngine.Color.white;
            return $"<color=#{UnityEngine.ColorUtility.ToHtmlStringRGB(color)}>{pc.Data.PlayerName}</color>";
        }
        /// <summary>
        /// 空白なしで打たれたコマンドを、空白ありの形に直す
        /// /hr → /h r ・ /hrジャッカル → /h r ジャッカル ・ /nr → /n r ・ /nri → /n r i ・ /hn → /h n ・ /nv → /n v ・ /ni → /n i ・ /ar → /a r ・ /ari → /a r i
        /// </summary>
        public static string[] NormalizeArgs(string[] args)
        {
            if (args == null || args.Length == 0 || string.IsNullOrEmpty(args[0])) return args;
            var head = args[0];
            var lower = head.ToLower();
            string[] split = null;
            foreach (var (prefix, cmd, sub) in new[] { ("/hr", "/h", "r"), ("/hn", "/h", "n"), ("/nr", "/n", "r"), ("/nv", "/n", "v"), ("/ar", "/a", "r") })
            {
                if (!lower.StartsWith(prefix)) continue;
                var rest = head.Substring(prefix.Length);
                split = rest.Length == 0 ? new[] { cmd, sub } : new[] { cmd, sub, rest };
                break;
            }
            // /ni ・ /nc など(/n + 陣営の文字)。/now などの既存のコマンドは陣営の文字にならないのでそのまま
            if (split == null && lower.StartsWith("/n") && lower.Length > 2 && Utils.ParseTeamFilter(head.Substring(2)) != null)
                split = new[] { "/n", head.Substring(2) };
            if (split == null) return args;
            return split.Concat(args.Skip(1)).ToArray();
        }
    }
}
