using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// ゲーム内からのバグ報告 /report (TOH_Zero)
/// ・ホストとモデレーターだけが使える。「/report 内容」で、Discord の「バグ修正」フォーラムに自動で投稿する
/// ・試合中に打つと、その試合が始まってからのログを付ける。試合後のロビーで打つと、直前の試合のログを付ける
///   (まだ試合をしていないロビーでは、直近のログを付ける)
/// ・送り先は Zero bot (Cloudflare の Worker)。ホストの PC から送る。送信は裏で行うので、試合は止まらない
/// ・ゲームの動きは変えない
/// </summary>
public static class BugReport
{
    private const string Url = "https://role-idea-bot.botsu221211.workers.dev/report";
    /// <summary>Zero bot の REPORT_KEY と同じもの(いたずらの投稿を減らすための合言葉)</summary>
    private const string Key = "QkCLMXxXPwUdSzJq4_L7ykf9DgcAMg46";
    private const string Title = "<color=#ff9f40>【バグ報告】</color>";
    private const float CooldownSeconds = 60f;
    private const long MaxRawBytes = 8L * 1024 * 1024;   // これより大きいログは圧縮(.gz)して送る
    private const long MaxSendBytes = 9L * 1024 * 1024;  // Discord の添付の上限より少し小さく
    private const long LobbyTailBytes = 1024 * 1024;     // 試合をしていない時に付ける直近のログの量

    private static string LogPath => Path.Combine(Environment.CurrentDirectory, "BepInEx", "LogOutput.log");

    /// <summary>今の(または直前の)試合が始まった時のログの位置。-1 = まだ試合をしていない</summary>
    private static long gameStartOffset = -1;
    /// <summary>直前の試合が終わった時のログの位置。-1 = 試合中・まだ決まっていない</summary>
    private static long gameEndOffset = -1;
    private static float gameEndAt = -1f;
    private static float lastSentAt = -999f;
    private static bool sending;
    /// <summary>裏で送った結果。メインのスレッドでチャットに出す (送り先の PlayerId, 文)</summary>
    private static readonly ConcurrentQueue<(byte to, string text, bool ok)> results = new();

    private static long LogLength()
    {
        try { return new FileInfo(LogPath).Length; }
        catch (Exception ex) { Logger.Swallowed(ex); return -1; }
    }

    [Attributes.GameModuleInitializer]
    public static void OnGameStart()
    {
        gameStartOffset = LogLength();
        gameEndOffset = -1;
        gameEndAt = -1f;
    }

    /// <summary>試合が終わった時(OutroPatch)。結果のログも入るように、少し待ってから位置を覚える</summary>
    public static void OnGameEnd() => gameEndAt = Time.realtimeSinceStartup;

    /// <summary>/report (ホストのチャット・ゲストのチャットの両方から)</summary>
    public static void Command(PlayerControl sender, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || sender == null) return;
        var isHost = sender.PlayerId == PlayerControl.LocalPlayer.PlayerId;
        if (!isHost && !Moderator.IsModerator(sender))
        {
            Reply(sender.PlayerId, "/report はホストとモデレーターだけが使えます。");
            return;
        }
        var text = string.Join(" ", args.Skip(1)).Trim();
        if (text == "")
        {
            Reply(sender.PlayerId, "使い方: /report 送る内容\n(例: /report 会議が終わらない)\nDiscord のバグ報告に、ログと一緒に自動で送ります。");
            return;
        }
        if (sending)
        {
            Reply(sender.PlayerId, "前の報告を送っているところです。少し待ってください。");
            return;
        }
        var wait = CooldownSeconds - (Time.realtimeSinceStartup - lastSentAt);
        if (wait > 0)
        {
            Reply(sender.PlayerId, $"報告は 1 分に 1 回までです。あと {Mathf.CeilToInt(wait)} 秒待ってください。");
            return;
        }

        // 状況とログの範囲は、ここ(メインのスレッド)で決める
        string phase;
        long from, to = -1;
        if (GameStates.IsInGame)
        {
            phase = GameStates.IsMeeting ? "試合中(会議)" : "試合中";
            from = gameStartOffset;
        }
        else if (gameStartOffset >= 0)
        {
            phase = "試合後のロビー";
            from = gameStartOffset;
            to = gameEndOffset;
        }
        else
        {
            phase = "ロビー(まだ試合なし)";
            from = -1;
        }
        var reporter = Moderator.StripPrefix(sender.Data?.PlayerName ?? sender.name);
        var by = isHost ? "ホスト" : "モデレーター";
        string map, mode;
        try { map = Constants.MapNames[Main.NormalOptions.MapId]; }
        catch (Exception ex) { Logger.Swallowed(ex); map = "?"; }
        mode = Options.CurrentGameMode.ToString();
        var players = Main.AllPlayerControls.Count(pc => pc != null && !CustomNetObject.Is(pc)).ToString();
        var to_ = sender.PlayerId;

        sending = true;
        lastSentAt = Time.realtimeSinceStartup;
        Reply(to_, "Discord のバグ報告に送っています…");
        Logger.Info($"バグ報告を送る: {by} {reporter} / {phase} / ログ {from}〜{to}", nameof(BugReport));

        Task.Run(async () =>
        {
            try
            {
                var (log, logName, note) = ReadLog(from, to, phase);
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
                using var form = NewForm();
                AddField(form, "text", text);
                AddField(form, "reporter", reporter);
                AddField(form, "by", by);
                AddField(form, "version", $"TOH_Zero v{Main.PluginVersion}");
                AddField(form, "phase", phase + note);
                AddField(form, "map", map);
                AddField(form, "mode", mode);
                AddField(form, "players", players);
                if (log != null)
                {
                    AddField(form, "logname", logName);
                    var file = new ByteArrayContent(log);
                    file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    file.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = Quote("log"), FileName = Quote(logName) };
                    form.Add(file);
                }
                using var req = new HttpRequestMessage(HttpMethod.Post, Url) { Content = form };
                req.Headers.Add("X-TOHZ-Report-Key", Key);
                using var res = await client.SendAsync(req);
                var body = await res.Content.ReadAsStringAsync();
                if (res.IsSuccessStatusCode)
                    results.Enqueue((to_, log != null ? $"送りました(ログ {log.Length / 1024}KB 付き)。ありがとうございます！" : "送りました。ありがとうございます！", true));
                else
                    results.Enqueue((to_, $"送れませんでした({(int)res.StatusCode}): {body}", false));
            }
            catch (Exception ex)
            {
                results.Enqueue((to_, $"送れませんでした: {ex.GetType().Name} {ex.Message}", false));
            }
        });
    }

    // .NET の MultipartFormDataContent は name=text のように名前を "" で囲まず、boundary は "" で囲む。
    // Cloudflare の Worker (request.formData()) はこれを読めずに 400 を返すので、ふつうの形 (name="text"・boundary=...) で送る
    private static MultipartFormDataContent NewForm()
    {
        var boundary = "----TOHZero" + Guid.NewGuid().ToString("N");
        var form = new MultipartFormDataContent(boundary);
        form.Headers.Remove("Content-Type");
        form.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=" + boundary);
        return form;
    }
    private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    private static void AddField(MultipartFormDataContent form, string name, string value)
    {
        var c = new StringContent(value ?? "", System.Text.Encoding.UTF8);
        c.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = Quote(name) };
        form.Add(c);
    }

    /// <summary>ログの範囲を読む(裏のスレッド)。大きすぎる時は圧縮する</summary>
    private static (byte[] data, string name, string note) ReadLog(long from, long to, string phase)
    {
        try
        {
            using var fs = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var end = to >= 0 && to <= fs.Length ? to : fs.Length;
            var start = from >= 0 && from <= end ? from : Math.Max(0, end - LobbyTailBytes);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
            var name = from >= 0 ? $"match-{stamp}.log" : $"recent-{stamp}.log";
            var note = "";
            // 圧縮しても入らないほど大きい時は、後ろ(新しい方)だけにする
            const long maxRead = 64L * 1024 * 1024;
            if (end - start > maxRead)
            {
                start = end - maxRead;
                note = "・ログが長いので後ろだけ";
            }
            var raw = new byte[end - start];
            fs.Seek(start, SeekOrigin.Begin);
            var read = 0;
            while (read < raw.Length)
            {
                var n = fs.Read(raw, read, raw.Length - read);
                if (n <= 0) break;
                read += n;
            }
            if (read < raw.Length) Array.Resize(ref raw, read);
            if (raw.Length <= MaxRawBytes) return (raw, name, note);

            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
                gz.Write(raw, 0, raw.Length);
            if (ms.Length > MaxSendBytes) return (null, "", note + "・ログが大きすぎて付けられませんでした");
            return (ms.ToArray(), name + ".gz", note);
        }
        catch (Exception ex)
        {
            return (null, "", $"・ログを読めませんでした({ex.GetType().Name})");
        }
    }

    private static void Reply(byte to, string text)
        => Utils.SendMessageAutoSplit(text, true, Title, to);

    /// <summary>毎フレーム: 試合が終わった後の位置を覚える・送った結果をチャットに出す</summary>
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    private static class HudUpdatePatch
    {
        public static void Postfix()
        {
            if (gameEndAt >= 0 && Time.realtimeSinceStartup - gameEndAt > 5f)
            {
                gameEndAt = -1f;
                gameEndOffset = LogLength();
            }
            while (results.TryDequeue(out var r))
            {
                sending = false;
                if (r.ok) Logger.Info($"バグ報告を送りました: {r.text}", nameof(BugReport));
                else Logger.Warn($"バグ報告を送れませんでした: {r.text}", nameof(BugReport));
                if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost) Reply(r.to, r.text);
            }
        }
    }
}
