using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// ロビー鬼ごっこ (/oni) (TOH_Zero)
/// ・ロビーで /oni と打つと始まる (/oni 秒数 で時間を決める。30〜300 秒、決めないと 90 秒)。誰が打ってもよい。/oni stop で終わる
/// ・ランダムな 1 人が鬼 (名前の前に「鬼」)。鬼がほかの人に近づくとタッチして、タッチされた人が次の鬼
/// ・鬼になってから 3 秒はタッチできない (すぐにタッチし返せないように)
/// ・時間が来た時に鬼だった人の負け。試合が始まったら終わる
/// ・名前は本人の画面ごとに見せているだけなので、プレイヤーのデータの名前は変えない
/// </summary>
public static class LobbyTag
{
    private static readonly string Title = "<color=#ff4040>【鬼ごっこ】</color>";
    private const string Mark = "<color=#ff4040>鬼</color> ";
    private const float TouchDistance = 0.7f;
    private const float TouchCooldown = 3f;

    private static bool running;
    private static byte oni = byte.MaxValue;
    private static float endAt, oniSince;
    private static bool warned;
    private static readonly Dictionary<byte, int> touches = new();

    private static IEnumerable<PlayerControl> Players
        => Main.AllPlayerControls.Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected);

    /// <summary>名前に鬼のマークを付ける</summary>
    public static string Decorate(byte playerId, string name)
        => running && playerId == oni ? Mark + name : name;

    /// <summary>/oni [秒数|stop]</summary>
    public static void Command(PlayerControl player, string[] args)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!GameStates.IsLobby)
        {
            Utils.SendMessageAutoSplit("/oni はロビーでだけ使えます。", true, Title, player.PlayerId);
            return;
        }
        var arg = args.Length > 1 ? args[1].ToLowerInvariant() : "";
        if (arg is "stop" or "end" or "やめ" or "終わり")
        {
            if (running) Finish($"{player.Data.PlayerName} が鬼ごっこを終わらせました。", false);
            return;
        }
        if (running)
        {
            Utils.SendMessageAutoSplit($"今は {NameOf(oni)} が鬼です。(残り {Mathf.CeilToInt(endAt - Time.realtimeSinceStartup)} 秒)\n終わらせるには /oni stop", true, Title, player.PlayerId);
            return;
        }
        var players = Players.ToArray();
        if (players.Length < 2)
        {
            Utils.SendMessageAutoSplit("鬼ごっこは 2 人以上いないとできません。", true, Title, player.PlayerId);
            return;
        }
        var seconds = int.TryParse(arg, out var s) ? Mathf.Clamp(s, 30, 300) : 90;
        running = true;
        warned = false;
        touches.Clear();
        endAt = Time.realtimeSinceStartup + seconds;
        var first = players[IRandom.Instance.Next(players.Length)];
        SetOni(first.PlayerId);
        Logger.Info($"開始 ({seconds}秒) 始めた人: {player.Data.PlayerName} / 最初の鬼: {first.Data.PlayerName}", nameof(LobbyTag));
        Utils.SendMessageAutoSplit($"鬼ごっこ スタート！ ({seconds}秒)\n最初の鬼は {first.Data.PlayerName}！\n鬼は近づいてタッチすると交代。時間が来た時に鬼だった人の負け。", true, Title);
    }

    /// <summary>ロビーで毎フレーム呼ぶ。タッチと時間切れを見る</summary>
    public static void Tick()
    {
        if (!running || !AmongUsClient.Instance.AmHost) return;
        if (!GameStates.IsLobby) { Stop(); return; }
        var now = Time.realtimeSinceStartup;
        if (now >= endAt)
        {
            Finish($"時間切れ！ 最後の鬼は {NameOf(oni)} … 負け！", true);
            return;
        }
        if (!warned && endAt - now <= 10f)
        {
            warned = true;
            Utils.SendMessageAutoSplit($"残り 10 秒！ 今の鬼は {NameOf(oni)}", true, Title);
        }
        var o = Utils.GetPlayerById(oni);
        if (o == null || o.Data == null || o.Data.Disconnected)
        {
            PickNewOni("鬼が抜けたので");
            return;
        }
        if (now - oniSince < TouchCooldown) return;
        var pos = o.GetTruePosition();
        foreach (var pc in Players)
        {
            if (pc.PlayerId == oni || Vector2.Distance(pos, pc.GetTruePosition()) > TouchDistance) continue;
            touches[oni] = touches.GetValueOrDefault(oni) + 1;
            Logger.Info($"{o.Data.PlayerName} → {pc.Data.PlayerName} にタッチ", nameof(LobbyTag));
            Utils.SendMessageAutoSplit($"{o.Data.PlayerName} が {pc.Data.PlayerName} にタッチ！ 次の鬼は {pc.Data.PlayerName}", true, Title);
            SetOni(pc.PlayerId);
            return;
        }
    }

    /// <summary>抜けた人が鬼なら、次のフレームの Tick で選び直す (ここでは何もしない)</summary>
    public static void OnPlayerJoined()
    {
        if (!running) return;
        _ = new LateTask(() => { if (running && GameStates.IsLobby) SendName(Utils.GetPlayerById(oni)); }, 2f, "LobbyTag.Join");
    }

    /// <summary>試合が始まる時に呼ぶ</summary>
    public static void OnGameStart() => Stop();

    private static void PickNewOni(string reason)
    {
        var players = Players.ToArray();
        if (players.Length < 2)
        {
            Finish("人が足りなくなったので、鬼ごっこを終わりました。", false);
            return;
        }
        var next = players[IRandom.Instance.Next(players.Length)];
        Utils.SendMessageAutoSplit($"{reason}、次の鬼は {next.Data.PlayerName}！", true, Title);
        SetOni(next.PlayerId);
    }

    private static void SetOni(byte playerId)
    {
        var before = Utils.GetPlayerById(oni);
        oni = playerId;
        oniSince = Time.realtimeSinceStartup;
        SendName(before);
        SendName(Utils.GetPlayerById(oni));
    }

    private static void Finish(string message, bool showResult)
    {
        if (showResult && touches.Count > 0)
        {
            var best = touches.Max(kv => kv.Value);
            var names = string.Join("・", touches.Where(kv => kv.Value == best).Select(kv => NameOf(kv.Key)));
            message += $"\n一番タッチした人: {names} ({best}回)";
        }
        Logger.Info($"終了: {message.Replace("\n", " / ")}", nameof(LobbyTag));
        Utils.SendMessageAutoSplit(message, true, Title);
        Stop();
    }

    private static void Stop()
    {
        if (!running) return;
        running = false;
        SendName(Utils.GetPlayerById(oni));
        oni = byte.MaxValue;
    }

    private static string NameOf(byte playerId) => Utils.GetPlayerById(playerId)?.Data?.PlayerName ?? "?";

    /// <summary>その人の名前 (鬼・準備OK のマーク付き) をほかの人の画面に送る</summary>
    private static void SendName(PlayerControl player)
    {
        var name = player?.Data?.PlayerName;
        if (string.IsNullOrEmpty(name)) return;
        var shown = ReadyCheck.Decorate(player.PlayerId, Decorate(player.PlayerId, name));
        foreach (var seer in Players)
        {
            if (seer.AmOwner) continue; // ホストの画面は毎フレームの名前の表示で付ける
            var clientId = seer.GetClientId();
            if (clientId < 0) continue;
            NameSender.Enqueue(player, seer, clientId, shown, false);
        }
    }
}
