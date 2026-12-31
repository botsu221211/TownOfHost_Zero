using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// リプレイ用の記録 (TOH_Zero・ホストだけ・ゲームの動きは変えない)
/// ・試合中、1 秒ごとに生きている人の位置と、キル・追放・会議・ボタン(シェイプ・ファントム・ペット・ベント・通報など)の時刻を覚える
/// ・試合が終わったら TOHZ_DATA/Replay/日時.txt に保存する (新しい 10 試合分だけ残す)
/// ・一緒に replay.html も作る (ブラウザで開くと、マップの上の動きを再生できる。ReplayPage)
/// ・たまにしか起きないバグを、後から「どこで・誰が・何を押したか」でたどるためのもの
/// </summary>
[HarmonyPatch]
public static class ReplayLog
{
    private const string Folder = "./TOHZ_DATA/Replay";
    private const int KeepFiles = 10;
    private const float PosInterval = 1f;
    /// <summary>試合が長すぎた時に、覚えすぎないための上限 (1 行 ≒ 200 バイト)</summary>
    private const int MaxLines = 20000;

    /// <summary>記録するボタンの合図 (名前で選ぶので、本編の番号が変わっても困らない)</summary>
    private static readonly HashSet<string> ButtonRpcs = new()
    {
        "CheckShapeshift", "CheckVanish", "CheckAppear", "CheckMurder", "CheckProtect", "ReportDeadBody",
        "Pet", "CancelPet", "CheckZipline", "CheckSporeTrigger", "UsePlatform", "EnterVent", "ExitVent", "BootFromVent",
    };

    private static readonly List<string> lines = new();
    private static bool recording;
    private static float startTime;
    private static float nextPos;
    private static bool roomsWritten;
    private static DateTime startedAt;

    private static string T => $"{Time.time - startTime:0.0}";
    private static string Who(PlayerControl pc)
        => pc == null ? "?" : $"{pc.PlayerId}:{pc.Data?.PlayerName}({pc.GetCustomRole()})";
    private static string Pos(PlayerControl pc)
    {
        var p = pc.GetTruePosition();
        return $"({p.x:0.0},{p.y:0.0})";
    }
    private static void Add(string line)
    {
        if (!recording) return;
        if (lines.Count >= MaxLines)
        {
            if (lines.Count == MaxLines) lines.Add($"{T} 記録の上限 ({MaxLines} 行) に達したので、ここから先は覚えない");
            return;
        }
        lines.Add(line);
    }

    /// <summary>役職が配られた直後に呼ぶ(ホスト)</summary>
    public static void Start()
    {
        lines.Clear();
        recording = AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;
        if (!recording) return;
        startTime = Time.time;
        nextPos = 0f;
        roomsWritten = false;
        startedAt = DateTime.Now;
        lines.Add($"# TOH_Zero {Main.PluginVersion} リプレイ記録 {startedAt:yyyy/MM/dd HH:mm:ss} マップ: {(MapNames)Main.NormalOptions.MapId} {Main.AllPlayerControls.Count()}人");
        lines.Add("# 時刻(秒) 種類 中身。POS は 1 秒ごとの生きている人の位置 (番号:(x,y))");
        foreach (var pc in Main.AllPlayerControls)
        {
            var subs = PlayerState.GetByPlayerId(pc.PlayerId)?.SubRoles;
            var subText = subs == null || subs.Count == 0 ? "" : " +" + string.Join("+", subs);
            lines.Add($"# 役職 {Who(pc)}{subText}");
            if (pc.Data != null) lines.Add($"# 色 {pc.PlayerId} #{ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[pc.Data.DefaultOutfit.ColorId])}");
        }
    }

    /// <summary>試合が終わった時に呼ぶ(ホスト)。ファイルに保存する</summary>
    public static void Save()
    {
        if (!recording) return;
        recording = false;
        try
        {
            lines.Add($"{T} END 勝ち: {CustomWinnerHolder.WinnerTeam} ({string.Join(",", Main.winnerList)})");
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, $"{startedAt:yyyyMMdd-HHmmss}.txt");
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
            foreach (var old in Directory.GetFiles(Folder, "*.txt").OrderByDescending(f => f).Skip(KeepFiles))
                File.Delete(old);
            ReplayPage.Write(Folder);
            Logger.Info($"リプレイの記録を保存 ({lines.Count} 行): {path}", nameof(ReplayLog));
        }
        catch (Exception ex)
        {
            Logger.Warn($"リプレイの記録の保存に失敗: {ex.Message}", nameof(ReplayLog));
        }
        lines.Clear();
    }

    /******** 記録する所 ********/

    [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate)), HarmonyPostfix]
    public static void TickPostfix()
    {
        if (!recording) return;
        try
        {
            if (!GameStates.IsInGame) return;
            if (Time.time - startTime < nextPos) return;
            nextPos = Time.time - startTime + PosInterval;
            if (GameStates.IsMeeting) return;
            if (!roomsWritten && ShipStatus.Instance != null)
            {
                roomsWritten = true; // 失敗しても 1 回だけ
                foreach (var room in ReplayPage.RoomLines().ToArray()) Add(room);
            }
            var sb = new StringBuilder($"{T} POS");
            foreach (var pc in Main.AllPlayerControls)
                if (pc != null && pc.IsAlive() && !CustomNetObject.Is(pc)) sb.Append(' ').Append(pc.PlayerId).Append(':').Append(Pos(pc));
            Add(sb.ToString());
        }
        catch (Exception ex) { Logger.Swallowed(ex); }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.HandleRpc)), HarmonyPrefix]
    public static void PlayerRpcPrefix(PlayerControl __instance, [HarmonyArgument(0)] byte callId) => OnRpc(__instance, callId);

    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.HandleRpc)), HarmonyPrefix]
    public static void PhysicsRpcPrefix(PlayerPhysics __instance, [HarmonyArgument(0)] byte callId) => OnRpc(__instance?.myPlayer, callId);

    private static void OnRpc(PlayerControl pc, byte callId)
    {
        if (!recording || pc == null) return;
        try
        {
            var name = ((RpcCalls)callId).ToString();
            if (ButtonRpcs.Contains(name)) Add($"{T} BTN {Who(pc)} {name} {Pos(pc)}");
        }
        catch (Exception ex) { Logger.Swallowed(ex); }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.MurderPlayer)), HarmonyPostfix]
    public static void MurderPostfix(PlayerControl __instance, [HarmonyArgument(0)] PlayerControl target)
    {
        if (!recording || target == null) return;
        try
        {
            var reason = PlayerState.GetByPlayerId(target.PlayerId)?.DeathReason;
            var result = target.Data != null && target.Data.IsDead ? "" : " (死ななかった)";
            // 爆発などは自分で倒れた形になるので、本当の犯人が別にいれば書いておく
            var real = PlayerState.GetByPlayerId(target.PlayerId)?.GetRealKiller() ?? byte.MaxValue;
            var by = real == byte.MaxValue || real == __instance.PlayerId ? "" : $" 犯人:{real}";
            Add($"{T} KILL {Who(__instance)} {Pos(__instance)} → {Who(target)} {Pos(target)} 死因:{reason}{result}{by}");
        }
        catch (Exception ex) { Logger.Swallowed(ex); }
    }

    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.Exiled)), HarmonyPostfix]
    public static void ExiledPostfix(PlayerControl __instance)
    {
        if (!recording) return;
        try { Add($"{T} EXILE {Who(__instance)} 死因:{PlayerState.GetByPlayerId(__instance.PlayerId)?.DeathReason}"); }
        catch (Exception ex) { Logger.Swallowed(ex); }
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start)), HarmonyPostfix]
    public static void MeetingStartPostfix()
    {
        if (!recording) return;
        try { Add($"{T} MEETING 始まり (生きている人 {Main.AllAlivePlayerControls.Count()}人)"); }
        catch (Exception ex) { Logger.Swallowed(ex); }
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.OnDestroy)), HarmonyPostfix]
    public static void MeetingEndPostfix()
    {
        if (!recording) return;
        Add($"{T} MEETING 終わり");
    }
}
