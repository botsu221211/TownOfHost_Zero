using System.Collections.Generic;
using Hazel;
using InnerNet;

namespace TownOfHostZero.Modules;

/// <summary>
/// 名前(SetName)の送信をまとめて、ペースを守って送る (TOH_Zero)
/// ・全員の名前を全員に送り直す(15 人で 225 個)のを 1 フレームで 1 個ずつ送ると、
///   公式サーバーに送りすぎ(Hacking)と判断されてホストが切断される(切断の直前の記録で確認)
/// ・同じ相手あての名前は数個ずつ 1 つにまとめて送る
/// ・1 秒あたりの数に上限を設け、超えた分は次のフレーム以降に送る(本人の名前を先に。同じ組は新しい名前だけ)
/// ・送りきれない状態が 3 秒続いたら、上限を下げる(途中の名前は新しいものに上書きされるので、送る数そのものが減る)。
///   10 秒落ち着いたら元に戻す。人が多い部屋で、送りすぎの切断とカクつきを減らす
/// </summary>
public static class NameSender
{
    /// <summary>1 秒あたりに送ってよい名前の数</summary>
    private const float RatePerSecond = 90f;
    /// <summary>混んでいる時の 1 秒あたりの数</summary>
    private const float BusyRatePerSecond = 60f;
    private const float BusyAfter = 3f;
    private const float CalmAfter = 10f;
    /// <summary>今の 1 秒あたりの数 (混んでいる時は下がる)</summary>
    public static float CurrentRate { get; private set; } = RatePerSecond;
    private static float backlogSince = -1f;
    private static float calmSince = -1f;
    /// <summary>まとめて一度に送ってよい数(貯めておける上限)。
    /// 120 だと会議の始まりに名前 120 個 + 役職の同期で 1 秒 200 件近くになり、Hacking で切断された (2026-12-18 に 2 回)</summary>
    private const float Burst = 30f;
    /// <summary>1 つにまとめる大きさの目安(バイト)。大きすぎるとサーバーで弾かれることがある</summary>
    private const int MaxPacketBytes = 600;
    /// <summary>直近 6 秒の送信 (名前以外も全部) がこれ以上なら、名前を送らずに待つ。
    /// サーバーの境目は 6 秒で約 330 件 (hamo の NetworkSafety)。名前以外の大事な通信のために余裕を残す</summary>
    private const int WindowSeconds = 6, WindowLimit = 220;

    private static float tokens = Burst;
    private static float lastRefill;
    private static int batchDepth;

    private class Entry
    {
        public PlayerControl Player;
        public PlayerControl Seer;
        public int ClientId;
        public string Name;
        public bool DontShowOnModdedClient;
    }
    /// <summary>まだ送っていない名前。(名前の持ち主, 見る人) → 最新の名前</summary>
    private static readonly Dictionary<(byte, byte), Entry> pending = new();
    private static readonly List<(byte, byte)> order = new();

    /// <summary>NotifyRoles などで名前をたくさん送る前に呼ぶ(終わるまで送らずにためる)</summary>
    public static void BeginBatch() => batchDepth++;
    /// <summary>ためた名前を送る</summary>
    public static void EndBatch()
    {
        if (batchDepth > 0) batchDepth--;
        if (batchDepth == 0) Flush();
    }

    /// <summary>名前を送る(すぐには送らず、ためてからまとめて送る)</summary>
    public static void Enqueue(PlayerControl player, PlayerControl seer, int clientId, string name, bool dontShowOnModdedClient)
    {
        var key = (player.PlayerId, seer.PlayerId);
        if (!pending.ContainsKey(key)) order.Add(key);
        pending[key] = new Entry { Player = player, Seer = seer, ClientId = clientId, Name = name, DontShowOnModdedClient = dontShowOnModdedClient };
        if (batchDepth == 0) Flush();
    }

    /// <summary>毎フレーム呼ぶ(前のフレームで送りきれなかった分を送る)</summary>
    public static void Update()
    {
        if (pending.Count > 0 && batchDepth == 0) Flush();
        AdjustRate();
    }

    /// <summary>送りきれない状態が続いたら上限を下げ、落ち着いたら戻す</summary>
    private static void AdjustRate()
    {
        var now = UnityEngine.Time.realtimeSinceStartup;
        if (pending.Count > 0)
        {
            calmSince = -1f;
            if (backlogSince < 0f) backlogSince = now;
            if (CurrentRate > BusyRatePerSecond && now - backlogSince >= BusyAfter)
            {
                CurrentRate = BusyRatePerSecond;
                tokens = UnityEngine.Mathf.Min(tokens, CurrentRate);
                Logger.Info($"名前の送信が {BusyAfter:0} 秒送りきれないので、1 秒あたり {RatePerSecond:0} → {BusyRatePerSecond:0} 個に下げる (待ち {pending.Count} 個)", nameof(NameSender));
            }
        }
        else
        {
            backlogSince = -1f;
            if (calmSince < 0f) calmSince = now;
            if (CurrentRate < RatePerSecond && now - calmSince >= CalmAfter)
            {
                CurrentRate = RatePerSecond;
                Logger.Info($"名前の送信が落ち着いたので、1 秒あたり {RatePerSecond:0} 個に戻す", nameof(NameSender));
            }
        }
    }

    /// <summary>試合の始まりなどで、送っていない分を捨てる</summary>
    [Attributes.GameModuleInitializer]
    public static void Clear()
    {
        pending.Clear();
        order.Clear();
        batchDepth = 0;
        CurrentRate = RatePerSecond;
        backlogSince = calmSince = -1f;
    }

    private static void Refill()
    {
        var now = UnityEngine.Time.realtimeSinceStartup;
        tokens = UnityEngine.Mathf.Min(UnityEngine.Mathf.Min(Burst, CurrentRate), tokens + (now - lastRefill) * CurrentRate);
        lastRefill = now;
    }

    private static void Flush()
    {
        if (pending.Count == 0) return;
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) { Clear(); return; }
        Refill();
        if (tokens < 1f) return;
        var room = WindowLimit - RpcTrace.RecentCount(WindowSeconds);
        if (room <= 0) return;

        // 送る順番: 本人の名前を先に(会議の画面などで本人の役職表示が遅れないように)、あとはためた順
        var send = new List<Entry>();
        var sendKeys = new List<(byte, byte)>();
        foreach (var selfFirst in new[] { true, false })
        {
            foreach (var key in order)
            {
                if (send.Count >= (int)tokens || send.Count >= room) break;
                if ((key.Item1 == key.Item2) != selfFirst) continue;
                if (!pending.TryGetValue(key, out var e)) continue;
                send.Add(e);
                sendKeys.Add(key);
            }
        }
        foreach (var key in sendKeys)
        {
            pending.Remove(key);
            order.Remove(key);
        }
        tokens -= send.Count;

        // 相手ごとにまとめて送る
        var byClient = new Dictionary<int, List<Entry>>();
        foreach (var e in send)
        {
            if (e.Player == null || e.Seer == null || e.Player.Data == null || e.ClientId < 0) continue;
            if (!byClient.TryGetValue(e.ClientId, out var list)) byClient[e.ClientId] = list = new();
            list.Add(e);
        }
        foreach (var (clientId, list) in byClient)
        {
            MessageWriter writer = null;
            foreach (var e in list)
            {
                if (writer == null)
                {
                    writer = MessageWriter.Get(SendOption.Reliable);
                    writer.StartMessage(6);
                    writer.Write(AmongUsClient.Instance.GameId);
                    writer.WritePacked(clientId);
                }
                writer.StartMessage(2);
                writer.WritePacked(e.Player.NetId);
                writer.Write((byte)RpcCalls.SetName);
                writer.Write(e.Player.Data.NetId);
                writer.Write(e.Name);
                writer.Write(e.DontShowOnModdedClient);
                writer.EndMessage();
                RpcTrace.Rpc(e.Player.NetId, (byte)RpcCalls.SetName, clientId);
                if (writer.Length >= MaxPacketBytes)
                {
                    SendAndRecycle(writer);
                    writer = null;
                }
            }
            if (writer != null) SendAndRecycle(writer);
        }
    }

    private static void SendAndRecycle(MessageWriter writer)
    {
        writer.EndMessage();
        AmongUsClient.Instance.SendOrDisconnect(writer);
        writer.Recycle();
    }
}
