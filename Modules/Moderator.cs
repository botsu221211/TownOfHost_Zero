using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// モデレーター (TownOfHost-hamo の Moderator を TOH_Zero 向けに移植・簡略化)
/// ・ホストが「/mod 対象」で、部屋の人をモデレーターに追加・解除する(もう一度打つと解除)
/// ・登録は TOHZ_DATA/moderator.txt に保存され、次に部屋を立てても引き継ぐ(フレンドコード / PUID で判定)
/// ・モデレーターはホストの代わりに、キック・BAN・廃村・会議の操作・開始などのコマンドを使える
/// ・ロビーでは名前の前に「モデレーター - 」が付く(試合が始まる時に外す)
/// </summary>
public static class Moderator
{
    private const string FilePath = "./TOHZ_DATA/moderator.txt";
    private const string NamePrefix = "<#ADE0EE>モデレーター</color> - ";
    private const string Title = "<color=#ADE0EE>【モデレーター】</color>";

    private sealed class Entry
    {
        public string FriendCode = "";
        public string Puid = "";
        public string Name = "";
    }
    private static readonly List<Entry> entries = new();
    private static bool loaded;
    /// <summary>試合開始のために名前から「モデレーター - 」を外している間は付け直さない</summary>
    private static bool namesStripped;
    private static float nextRefreshTime;

    // ───────────────────────── 登録の読み書き ─────────────────────────
    private static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        entries.Clear();
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            if (!File.Exists(FilePath)) File.WriteAllText(FilePath, "# フレンドコード,PUID,名前\n");
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                var line = raw?.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                var parts = line.Split(',', 3);
                var e = new Entry
                {
                    FriendCode = NormalizeFc(parts.ElementAtOrDefault(0)),
                    Puid = (parts.ElementAtOrDefault(1) ?? "").Trim(),
                    Name = (parts.ElementAtOrDefault(2) ?? "").Trim(),
                };
                if (e.FriendCode != "" || e.Puid != "") entries.Add(e);
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"moderator.txt の読み込みに失敗: {ex.Message}", nameof(Moderator));
        }
    }
    private static void Save()
    {
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            var lines = new List<string> { "# フレンドコード,PUID,名前" };
            lines.AddRange(entries.Select(e => $"{e.FriendCode},{e.Puid},{e.Name}"));
            File.WriteAllLines(FilePath, lines);
            Logger.Info($"moderator.txt を保存 ({entries.Count}人)", nameof(Moderator));
        }
        catch (Exception ex)
        {
            Logger.Warn($"moderator.txt の保存に失敗: {ex.Message}", nameof(Moderator));
        }
    }
    private static string NormalizeFc(string fc)
        => string.IsNullOrWhiteSpace(fc) ? "" : fc.Trim().Replace(':', '#').ToUpperInvariant();

    private static Entry FindEntry(PlayerControl pc)
    {
        EnsureLoaded();
        var client = pc?.GetClient();
        if (client == null) return null;
        var fc = NormalizeFc(client.FriendCode);
        var puid = client.ProductUserId ?? "";
        return entries.FirstOrDefault(e =>
            (fc != "" && e.FriendCode == fc) || (puid != "" && e.Puid != "" && string.Equals(e.Puid, puid, StringComparison.OrdinalIgnoreCase)));
    }

    public static bool IsModerator(PlayerControl pc) => pc != null && !IsHost(pc) && FindEntry(pc) != null;
    /// <summary>ホストかモデレーターか(霊界からの個人秘匿など)</summary>
    public static bool IsHostOrModerator(PlayerControl pc) => IsHost(pc) || IsModerator(pc);
    private static bool IsHost(PlayerControl pc)
        => pc != null && (pc.PlayerId == PlayerControl.LocalPlayer?.PlayerId || pc.GetClientId() == AmongUsClient.Instance.HostId);

    // ───────────────────────── 設定(モデレーターが使えるコマンドのオン/オフ) ─────────────────────────
    private static readonly (string key, string[] cmds)[] CommandOptionDefs =
    {
        ("ModCmdKick", new[] { "/kick" }),
        ("ModCmdBan", new[] { "/ban" }),
        ("ModCmdSay", new[] { "/say" }),
        ("ModCmdEnd", new[] { "/end", "/廃村" }),
        ("ModCmdMf", new[] { "/mf" }),
        ("ModCmdFm", new[] { "/fm" }),
        ("ModCmdStart", new[] { "/start" }),
        ("ModCmdCs", new[] { "/cs" }),
        ("ModCmdBo", new[] { "/bo" }),
        ("ModCmdKill", new[] { "/kill" }),
        ("ModCmdGhostWhisper", new[] { "/c" }),
        ("ModCmdMs", new[] { "/ms" }),
    };
    private static readonly Dictionary<string, OptionItem> CommandOptions = new();

    public static void SetupCustomOption(int id)
    {
        TextOptionItem.Create(id, "Head.ModeratorCommands", TabGroup.ModMainSettings)
            .SetColor(new Color32(173, 224, 238, 255))
            .SetGameMode(CustomGameMode.All);
        for (int i = 0; i < CommandOptionDefs.Length; i++)
        {
            var (key, cmds) = CommandOptionDefs[i];
            var opt = BooleanOptionItem.Create(id + 1 + i, key, true, TabGroup.ModMainSettings, false)
                .SetGameMode(CustomGameMode.All);
            foreach (var c in cmds) CommandOptions[c] = opt;
        }
    }

    /// <summary>モデレーターがそのコマンドを使えるか(設定でオフにしたものは使えない)。/c は霊界からの個人秘匿</summary>
    public static bool IsAllowedForModerator(string cmd)
        => !CommandOptions.TryGetValue(cmd, out var opt) || opt.GetBool();

    /// <summary>霊界からでも個人秘匿を送れる・霊界の人に送れるか(ホストは常に。モデレーターは設定がオンの時)</summary>
    public static bool CanGhostWhisper(PlayerControl pc)
        => IsHost(pc) || (IsModerator(pc) && IsAllowedForModerator("/c"));

    // ───────────────────────── コマンド ─────────────────────────
    /// <summary>モデレーター用のコマンド(これ以外は今まで通り)</summary>
    private static bool IsModeratorCommand(string cmd)
        => cmd is "/kick" or "/ban" or "/say" or "/end" or "/廃村" or "/mf" or "/fm" or "/start" or "/cs" or "/bo" or "/kill" or "/ms";

    /// <summary>
    /// ホストのチャット・ゲストのチャットの両方から呼ぶ。モデレーター関係のコマンドなら処理して true を返す。
    /// ホスト自身の /say /end /mf /bo は今まで通りホスト用の処理を使うので、ここでは扱わない
    /// </summary>
    public static bool TryHandleCommand(PlayerControl sender, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || sender == null || args == null || args.Length == 0) return false;
        var cmd = args[0].ToLowerInvariant();
        var fromHost = IsHost(sender);

        if (cmd == "/mod")
        {
            if (!fromHost)
            {
                Reply(sender, "/mod はホストだけが使えます。");
                return true;
            }
            HandleMod(sender, args);
            return true;
        }
        if (!IsModeratorCommand(cmd)) return false;
        if (fromHost && cmd is "/say" or "/end" or "/廃村" or "/mf" or "/bo") return false;
        if (!fromHost && !IsModerator(sender))
        {
            Reply(sender, "このコマンドはモデレーターだけが使えます。");
            return true;
        }
        if (!fromHost && !IsAllowedForModerator(cmd))
        {
            Reply(sender, "このコマンドは、今の設定ではモデレーターは使えません。");
            return true;
        }

        Logger.Info($"{sender.GetNameWithRole()} がモデレーターコマンド: {string.Join(" ", args)}", nameof(Moderator));
        switch (cmd)
        {
            case "/kick": HandleKick(sender, args, false); break;
            case "/ban": HandleKick(sender, args, true); break;
            case "/say": HandleSay(sender, args); break;
            case "/end":
            case "/廃村":
                if (!AutoAbort.EndAsDraw($"モデレーター {PlainName(sender)} の /end"))
                    Reply(sender, "廃村は試合中(役職の割り当て後)だけ使えます。");
                break;
            case "/mf":
                if (GameStates.IsMeeting && MeetingHud.Instance != null) ForceEndMeeting();
                else Reply(sender, "/mf は会議中だけ使えます。");
                break;
            case "/fm": HandleForceMeeting(sender); break;
            case "/ms":
                if (GameStates.IsMeeting && MeetingHud.Instance != null) ForceSkipMeeting(sender);
                else Reply(sender, "/ms は会議中だけ使えます。");
                break;
            case "/start": HandleStart(sender, args); break;
            case "/cs":
                if (GameStates.IsCountDown) GameStartManager.Instance.ResetStartState();
                else Reply(sender, "/cs は開始のカウントダウン中だけ使えます。");
                break;
            case "/bo":
                if (GameStates.InGame) Main.AllPlayerControls.Do(pc => pc.KillFlash());
                break;
            case "/kill": HandleKill(sender, args); break;
        }
        return true;
    }

    private static void Reply(PlayerControl to, string text)
    {
        if (to == null) return;
        Utils.SendMessageAutoSplit(text, true, Title, to.PlayerId);
    }

    internal static string PlainName(PlayerControl pc)
        => StripPrefix(pc?.Data?.PlayerName ?? pc?.name ?? "").RemoveHtmlTags().Trim();

    /// <summary>/mod: 引数なしで一覧、対象を指定するとモデレーターに追加(すでにモデレーターなら解除)</summary>
    private static void HandleMod(PlayerControl host, string[] args)
    {
        EnsureLoaded();
        var key = string.Join(" ", args.Skip(1)).Trim();
        if (key == "")
        {
            var list = entries.Count == 0
                ? "(まだいません)"
                : string.Join("\n", entries.Select(e => $"・{(e.Name == "" ? "(名前不明)" : e.Name)}  {e.FriendCode}"));
            Reply(host, $"モデレーター一覧:\n{list}\n\n/mod <ID・色・名前・フレンドコード> で追加・解除できます。");
            return;
        }

        var target = FindTarget(key);
        if (target != null)
        {
            if (IsHost(target))
            {
                Reply(host, "ホストはモデレーターにできません。");
                return;
            }
            var existing = FindEntry(target);
            if (existing != null)
            {
                entries.Remove(existing);
                Save();
                Reply(host, $"{PlainName(target)} をモデレーターから外しました。");
                Utils.SendMessageAutoSplit("あなたはモデレーターから外されました。", true, Title, target.PlayerId);
            }
            else
            {
                var client = target.GetClient();
                var fc = NormalizeFc(client?.FriendCode);
                var puid = client?.ProductUserId ?? "";
                if (fc == "" && puid == "")
                {
                    Reply(host, "フレンドコードが取れないため追加できません。");
                    return;
                }
                entries.Add(new Entry { FriendCode = fc, Puid = puid, Name = PlainName(target).Replace(',', ' ') });
                Save();
                Reply(host, $"{PlainName(target)} をモデレーターにしました。");
                Utils.SendMessageAutoSplit("あなたはモデレーターになりました。\n/h でモデレーター用のコマンドを確認できます。", true, Title, target.PlayerId);
            }
            RefreshNames(force: true);
            return;
        }

        // 部屋にいない人: 登録済みのフレンドコードか名前で解除
        var fcKey = NormalizeFc(key);
        var removed = entries.RemoveAll(e => e.FriendCode == fcKey || string.Equals(e.Name, key, StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
        {
            Save();
            Reply(host, $"{key} をモデレーターから外しました。");
        }
        else Reply(host, $"「{key}」に当てはまる人が見つかりません。");
    }

    /// <summary>ID・色・フレンドコード・名前の順で、部屋の人を探す</summary>
    internal static PlayerControl FindTarget(string key)
    {
        key = key.Trim();
        if (byte.TryParse(key, out var id))
        {
            var byId = Utils.GetPlayerById(id);
            if (byId != null) return byId;
        }
        var fc = NormalizeFc(key);
        var byFc = Main.AllPlayerControls.FirstOrDefault(pc => NormalizeFc(pc.GetClient()?.FriendCode) == fc && fc != "");
        if (byFc != null) return byFc;
        var byColor = ChatCommands.FindPlayerByColorName(key);
        if (byColor != null) return byColor;
        return Main.AllPlayerControls.FirstOrDefault(pc => string.Equals(PlainName(pc), key, StringComparison.OrdinalIgnoreCase));
    }

    private static void HandleKick(PlayerControl sender, string[] args, bool ban)
    {
        var label = ban ? "/ban" : "/kick";
        if (args.Length < 2)
        {
            Reply(sender, $"使い方: {label} <ID・色・名前>");
            return;
        }
        var target = FindTarget(string.Join(" ", args.Skip(1)));
        if (target == null)
        {
            Reply(sender, "その人が見つかりません。");
            return;
        }
        if (target.PlayerId == sender.PlayerId)
        {
            Reply(sender, "自分には使えません。");
            return;
        }
        if (IsHost(target) || IsModerator(target))
        {
            Reply(sender, "ホストとモデレーターはキック・BANできません。");
            return;
        }
        var clientId = target.GetClientId();
        if (clientId == -1)
        {
            Reply(sender, "その人の接続が見つかりません。");
            return;
        }
        var name = PlainName(target);
        AmongUsClient.Instance.KickPlayer(clientId, ban);
        Utils.SendMessageAutoSplit($"{name} が{(ban ? "BAN" : "キック")}されました。", true, Title);
    }

    /// <summary>/kill: 指定した人を強制的に死亡させる(ホストとモデレーター。試合中のみ)</summary>
    private static void HandleKill(PlayerControl sender, string[] args)
    {
        if (args.Length < 2)
        {
            Reply(sender, "使い方: /kill <色・ID・名前>");
            return;
        }
        if (!GameStates.IsInGame || !Main.IsSetRoleFinished || CustomWinnerHolder.WinnerTeam != CustomWinner.Default)
        {
            Reply(sender, "/kill は試合中だけ使えます。");
            return;
        }
        if (ExileController.Instance != null || AntiBlackout.IsCached && !GameStates.IsMeeting)
        {
            Reply(sender, "追放画面の間は使えません。少し待ってから使ってください。");
            return;
        }
        var target = FindTarget(string.Join(" ", args.Skip(1)));
        if (target == null)
        {
            Reply(sender, "その人が見つかりません。");
            return;
        }
        if (!target.IsAlive())
        {
            Reply(sender, $"{PlainName(target)} はもう死んでいます。");
            return;
        }
        var name = PlainName(target);
        Logger.Info($"{sender.GetNameWithRole()} が /kill で {target.GetNameWithRole()} を死亡させた", nameof(Moderator));
        if (GameStates.IsMeeting && MeetingHud.Instance != null)
            MeetingHudPatch.ExecutePlayer(target);
        else
        {
            PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Execution;
            target.RpcMurderPlayer(target);
        }
        Utils.SendMessageAutoSplit($"{name} が強制的に死亡させられました。", true, Title);
    }

    private static void HandleSay(PlayerControl sender, string[] args)
    {
        if (args.Length < 2)
        {
            Reply(sender, "使い方: /say <内容>");
            return;
        }
        var body = string.Join(" ", args.Skip(1)).Replace("<", "＜").Replace(">", "＞");
        Utils.SendMessageAutoSplit(body, true, $"<color=#ADE0EE>{PlainName(sender)}(モデレーター)からの伝言</color>");
    }

    private static void HandleForceMeeting(PlayerControl sender)
    {
        if (!GameStates.IsInTask || !Main.IsSetRoleFinished || ExileController.Instance != null || MeetingHud.Instance != null)
        {
            Reply(sender, "/fm はタスク中だけ使えます。");
            return;
        }
        // 通報者の緊急ボタンの回数が 1 減るので、ホストが生きていればホストを通報者にする(ホストの回数は後で元に戻す)。
        // 本編は死んだ人の通報を受け付けないので、ホストが死んでいれば送った人・生きている誰かを通報者にする
        var host = PlayerControl.LocalPlayer;
        var reporter = host != null && host.IsAlive() ? host
            : sender.IsAlive() ? sender : Main.AllAlivePlayerControls.FirstOrDefault();
        if (reporter == null) return;
        ReportDeadBodyPatch.ForceMeeting(reporter);
    }

    private static void HandleStart(PlayerControl sender, string[] args)
    {
        if (!GameStates.IsLobby || GameStartManager.Instance == null)
        {
            Reply(sender, "/start はロビーでだけ使えます。");
            return;
        }
        var sec = 5;
        if (args.Length >= 2 && !int.TryParse(args[1], out sec))
        {
            Reply(sender, "使い方: /start <秒数(0〜600)>");
            return;
        }
        sec = Mathf.Clamp(sec, 0, 600);
        var gsm = GameStartManager.Instance;
        if (gsm.startState != GameStartManager.StartingStates.NotStarting) return;
        // スタートボタンと同じ処理(設定の確認・保存)を通してから、カウントダウンの秒数だけ変える
        gsm.BeginGame();
        if (gsm.startState == GameStartManager.StartingStates.Countdown)
            gsm.countDownTimer = Mathf.Max(sec, 0.1f);
    }

    /// <summary>
    /// /mf: 今の投票で会議を終わらせる(その時点で一番票が多い人が追放される)。
    /// 投票の集計ができない時だけ、今まで通り会議を閉じる
    /// </summary>
    public static void ForceEndMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || MeetingHud.Instance == null) return;
        var manager = MeetingVoteManager.Instance;
        if (manager != null)
        {
            try
            {
                Logger.Info("/mf で今の投票のまま会議を終了します", nameof(Moderator));
                // 途中で終わらせるので、まだ投票していない人に「未投票」の罰(投票モード)は適用しない
                manager.EndMeeting(applyVoteMode: false);
                return;
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, nameof(Moderator));
            }
        }
        MeetingHud.Instance.RpcClose();
    }

    /// <summary>
    /// /ms: 今までの投票を全部消して、スキップで会議を終わらせる(誰も追放されない)
    /// </summary>
    public static void ForceSkipMeeting(PlayerControl sender)
    {
        if (!AmongUsClient.Instance.AmHost || MeetingHud.Instance == null) return;
        Logger.Info($"{sender?.GetNameWithRole()} の /ms で会議を強制スキップします", nameof(Moderator));
        Utils.SendMessageAutoSplit("会議を強制スキップしました。", true, IsHost(sender) ? "<color=#ffd84d>【ホスト】</color>" : Title);
        var manager = MeetingVoteManager.Instance;
        if (manager != null)
        {
            try
            {
                manager.ClearVotes();
                // 途中で終わらせるので、まだ投票していない人に「未投票」の罰(投票モード)は適用しない
                manager.EndMeeting(applyVoteMode: false);
                return;
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, nameof(Moderator));
            }
        }
        MeetingHud.Instance.RpcClose();
    }

    /// <summary>/h に足すモデレーター用コマンドの説明</summary>
    public static string HelpText()
    {
        var lines = new (string cmd, string text)[]
        {
            ("/kick", "/kick <ID・色・名前> - キックする"),
            ("/ban", "/ban <ID・色・名前> - BANする"),
            ("/say", "/say <内容> - 全員に伝言を出す"),
            ("/end", "/end - 廃村にする(試合中)"),
            ("/mf", "/mf - 会議を終わらせる(会議中)"),
            ("/fm", "/fm - 強制的に会議を開く(タスク中)"),
            ("/ms", "/ms - 会議を強制スキップする(会議中・誰も追放されない)"),
            ("/start", "/start <秒> - 開始のカウントダウンを始める(ロビー)"),
            ("/cs", "/cs - 開始のカウントダウンを止める"),
            ("/bo", "/bo - 全員の画面を光らせる(試合中)"),
            ("/kill", "/kill <色・ID・名前> - その人を強制的に死亡させる(試合中)"),
            ("/c", "/c <色> <内容> - 霊界からでも個人秘匿を送れる"),
            ("/report", "/report ・ /rp <内容> - Discord のバグ報告に送る(試合のログ付き)"),
        };
        var allowed = lines.Where(l => IsAllowedForModerator(l.cmd)).Select(l => "\n" + l.text).ToList();
        if (allowed.Count == 0) return "";
        return "\n\n<color=#ADE0EE>【モデレーター用】</color>" + string.Concat(allowed);
    }

    // ───────────────────────── ロビーの名前表示 ─────────────────────────
    private static bool HasPrefix(string name) => !string.IsNullOrEmpty(name) && name.StartsWith(NamePrefix, StringComparison.Ordinal);
    public static string StripPrefix(string name) => HasPrefix(name) ? name.Substring(NamePrefix.Length) : (name ?? "");

    /// <summary>ロビーにいる間、モデレーターの名前に「モデレーター - 」を付け、外れた人からは外す</summary>
    private static void RefreshNames(bool force = false)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsLobby || namesStripped) return;
        if (!force && Time.time < nextRefreshTime) return;
        nextRefreshTime = Time.time + 0.5f;

        foreach (var pc in Main.AllPlayerControls)
        {
            if (pc == null || pc.Data == null || IsHost(pc)) continue;
            var current = pc.Data.PlayerName ?? "";
            var baseName = StripPrefix(current);
            if (string.IsNullOrWhiteSpace(baseName)) continue;
            var wanted = IsModerator(pc) ? NamePrefix + baseName : baseName;
            if (current == wanted) continue;
            pc.RpcSetName(wanted);
        }
    }

    /// <summary>試合が始まる時に「モデレーター - 」を外す(役職の表示や結果に混ざらないように)</summary>
    public static void StripNamesForGame()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        namesStripped = true;
        // ここで例外が出ると試合開始(AmongUsClient.StartGame)ごと止まって暗転したままになるので、絶対に外へ投げない
        foreach (var pc in Main.AllPlayerControls)
        {
            try
            {
                if (pc == null || pc.Data == null) continue;
                var current = pc.Data.PlayerName ?? "";
                if (!HasPrefix(current)) continue;
                var baseName = StripPrefix(current);
                pc.RpcSetName(baseName);
                // AllPlayerNames は最初の試合が始まるまで null
                if (Main.AllPlayerNames != null && Main.AllPlayerNames.ContainsKey(pc.PlayerId)) Main.AllPlayerNames[pc.PlayerId] = baseName;
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, nameof(Moderator));
            }
        }
    }

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Update))]
    private static class LobbyUpdatePatch
    {
        public static void Postfix() => RefreshNames();
    }

    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Start))]
    private static class LobbyStartPatch
    {
        public static void Postfix()
        {
            namesStripped = false;
            RefreshNames(force: true);
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.StartGame))]
    private static class StartGamePatch
    {
        [HarmonyPriority(Priority.First)]
        public static void Prefix() => StripNamesForGame();
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.ResetStartState))]
    private static class ResetStartPatch
    {
        public static void Postfix()
        {
            if (!GameStates.IsLobby) return;
            namesStripped = false;
        }
    }
}
