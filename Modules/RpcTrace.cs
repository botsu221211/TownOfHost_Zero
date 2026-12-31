using System.Text;
using HarmonyLib;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// 送った通信の記録 (TOH_Zero)。直近の 200 件だけを覚えておき、ホストが「Hacking」で切断された時だけログに書き出す
/// (公式サーバーに送りすぎ・おかしな通信と判断されて切断された時に、直前に何を送ったか分かるように)
/// </summary>
public static class RpcTrace
{
    /// <summary>覚えておく数 (直近 6 秒の件数を数えられるように多めに)</summary>
    private const int Size = 600;
    /// <summary>切断の時にログに書き出す数</summary>
    private const int DumpSize = 200;
    private static readonly float[] times = new float[Size];
    private static readonly string[] kinds = new string[Size];
    private static readonly uint[] netIds = new uint[Size];
    private static readonly int[] targets = new int[Size];
    private static int count;

    /// <summary>RPC(callId)を 1 つ送った</summary>
    public static void Rpc(uint netId, byte callId, int targetClientId) => Add(null, callId, netId, targetClientId);
    /// <summary>そのほかの送信(まとめて送るメッセージ・データ)</summary>
    public static void Other(string kind, uint netId = 0, int targetClientId = -1) => Add(kind, 0, netId, targetClientId);

    private static void Add(string kind, byte callId, uint netId, int target)
    {
        var i = count % Size;
        times[i] = Time.realtimeSinceStartup;
        kinds[i] = kind ?? ("#" + callId);
        netIds[i] = netId;
        targets[i] = target;
        count++;
    }

    /// <summary>直近 seconds 秒に送った件数 (公式サーバーは数秒分をまとめて数えて、多すぎると Hacking で切断する)</summary>
    public static int RecentCount(float seconds)
    {
        var now = Time.realtimeSinceStartup;
        var n = Mathf.Min(count, Size);
        var c = 0;
        for (int k = count - 1; k >= count - n; k--)
        {
            if (now - times[k % Size] > seconds) break;
            c++;
        }
        return c;
    }

    /// <summary>覚えている分をログに書き出す</summary>
    public static void Dump(string reason)
    {
        if (count == 0) return;
        var now = Time.realtimeSinceStartup;
        var n = Mathf.Min(count, Size);
        var sb = new StringBuilder();
        sb.Append($"切断({reason})の直前に送った通信 {Mathf.Min(n, DumpSize)}件 (古い順。秒は切断の何秒前か)");
        // 1 秒ごとの件数
        var perSecond = new int[6];
        for (int k = count - n; k < count; k++)
        {
            var i = k % Size;
            var ago = now - times[i];
            if (ago < 6f) perSecond[(int)ago]++;
            if (k < count - DumpSize) continue;
            sb.Append($"\n  -{ago:0.00}s {Name(kinds[i])} net:{netIds[i]} to:{(targets[i] < 0 ? "All" : targets[i].ToString())}");
        }
        sb.Append($"\n  件数/秒(直前から): {string.Join(", ", perSecond)} (6 秒で {RecentCount(6f)} 件)");
        Logger.Info(sb.ToString(), "RpcTrace");
        // ゲームを起動し直すと BepInEx のログは消えるので、別のファイルにも残す(追記)
        try
        {
            System.IO.Directory.CreateDirectory("TOHZ_DATA");
            System.IO.File.AppendAllText("./TOHZ_DATA/DisconnectTrace.log",
                $"===== {System.DateTime.Now:yyyy-MM-dd HH:mm:ss} =====\n{sb}\n\n");
        }
        catch (System.Exception ex)
        {
            Logger.Warn($"DisconnectTrace.log に書けませんでした: {ex.Message}", "RpcTrace");
        }
    }

    private static string Name(string kind)
    {
        if (kind == null || kind.Length < 2 || kind[0] != '#') return kind;
        if (!byte.TryParse(kind.Substring(1), out var id)) return kind;
        return $"{RPC.GetRpcName(id)}({id})";
    }

}
