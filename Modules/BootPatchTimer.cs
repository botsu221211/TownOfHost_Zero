using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;

namespace TownOfHostZero.Modules;

/// <summary>
/// 起動時の Harmony の差し込み (TOH_Zero)。Harmony.PatchAll と同じ順で 1 クラスずつ差し込み、時間を測って、
/// 遅いものから順にログ (BootTime) に出す。起動を速くする時の目安
/// </summary>
public static class BootPatchTimer
{
    public static void PatchAll(Harmony harmony)
    {
        var times = new List<(string name, long ms)>();
        foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Main).Assembly))
        {
            var sw = Stopwatch.StartNew();
            harmony.CreateClassProcessor(type).Patch();
            if (sw.ElapsedMilliseconds > 0) times.Add((type.FullName, sw.ElapsedMilliseconds));
        }
        var top = times.OrderByDescending(x => x.ms).Take(25).Select(x => $"{x.ms}ms {x.name}");
        Logger.Info($"差し込みの遅い順 (クラス {times.Count} 個で合計 {times.Sum(x => x.ms)}ms):\n" + string.Join("\n", top), "BootTime");
    }
}
