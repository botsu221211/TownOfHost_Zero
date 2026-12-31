using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using UnityEngine;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// リプレイを見るページ (TOH_Zero)。保存してある試合の記録を全部入れた TOHZ_DATA/Replay/replay.html を作る。
/// ブラウザで開くと、マップの上の動きを再生できる (ネットにはつながない)。ページの元は Resources/Replay.html
/// </summary>
public static class ReplayPage
{
    private const string Resource = "TownOfHost_Zero.Resources.Replay.html";
    private const string Start = "/*DATA*/", End = "/*END*/";

    public static void Write(string folder)
    {
        try
        {
            using var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource);
            if (stream == null) { Logger.Warn("リプレイのページの元が見つからない", nameof(ReplayPage)); return; }
            var page = new StreamReader(stream, Encoding.UTF8).ReadToEnd();
            var data = new Dictionary<string, object>
            {
                ["files"] = Directory.GetFiles(folder, "*.txt")
                    .Select(f => new Dictionary<string, string> { ["name"] = Path.GetFileName(f), ["text"] = File.ReadAllText(f) }).ToArray(),
                ["roles"] = RoleNames(),
                ["reasons"] = Enum.GetValues<CustomDeathReason>().Distinct().ToDictionary(r => r.ToString(), r => Translator.GetString($"DeathReason.{r}")),
            };
            // JSON の < > & は \u003C の形になるので、名前に何が入っていてもページは壊れない
            var json = JsonSerializer.Serialize(data);
            int from = page.IndexOf(Start, StringComparison.Ordinal), to = page.IndexOf(End, StringComparison.Ordinal);
            var path = Path.Combine(folder, "replay.html");
            File.WriteAllText(path, page[..from] + json + page[(to + End.Length)..], new UTF8Encoding(false));
            Logger.Info($"リプレイのページを作った: {path}", nameof(ReplayPage));
        }
        catch (Exception ex) { Logger.Warn($"リプレイのページを作れなかった: {ex.Message}", nameof(ReplayPage)); }
    }

    /// <summary>役職と勝った陣営の、日本語の名前と色</summary>
    private static Dictionary<string, string[]> RoleNames()
    {
        var names = new Dictionary<string, string[]>();
        foreach (var role in Enum.GetValues<CustomRoles>().Distinct())
            if (Translator.HasString(role.ToString()))
                names[role.ToString()] = new[] { Utils.GetRoleName(role), string.IsNullOrEmpty(Utils.GetRoleColorCode(role)) ? "#e4eaf2" : "#" + ColorUtility.ToHtmlStringRGB(Utils.GetRoleColor(role)) };
        names["Draw"] = new[] { "廃村", "#aaaaaa" };
        names["None"] = new[] { "なし", "#aaaaaa" };
        return names;
    }

    /// <summary>今のマップの部屋の形 (1 部屋 1 行「# 部屋 名前＜タブ＞x,y x,y …」)</summary>
    public static IEnumerable<string> RoomLines()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var room in ShipStatus.Instance.AllRooms)
        {
            if (room == null || room.roomArea == null || room.RoomId is SystemTypes.Hallway or SystemTypes.Outside) continue;
            var points = new List<Vector2>();
            var polygon = room.roomArea.TryCast<PolygonCollider2D>();
            if (polygon != null)
                foreach (var p in polygon.GetPath(0)) points.Add(polygon.transform.TransformPoint(p + polygon.offset));
            else
            {
                Vector2 min = room.roomArea.bounds.min, max = room.roomArea.bounds.max;
                points.AddRange(new[] { min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y) });
            }
            yield return $"# 部屋 {DestroyableSingleton<TranslationController>.Instance.GetString(room.RoomId)}\t"
                + string.Join(" ", points.Select(p => p.x.ToString("0.0", inv) + "," + p.y.ToString("0.0", inv)));
        }
    }
}
