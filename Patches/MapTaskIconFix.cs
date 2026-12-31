using HarmonyLib;
using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// 同じタスクが 2 つある時に、終えてもマップの黄色い印が消えないのを直す (TOH_Zero・MOD を入れた人の画面だけ)。
/// ゲーム本体はマップの印を「タスクの名前 + 番号」で覚えるので、同じタスクが 2 つあると名前がぶつかり、
/// 2 つ目の印が覚えられないまま残る。ぶつからない名前で覚え、タスクを終えたら開いているマップの印を作り直す。
/// 試合の流れには影響しない (SuperNewRoles の FixMapIcons と同じ直し方)
/// </summary>
[HarmonyPatch(typeof(MapTaskOverlay), nameof(MapTaskOverlay.SetIconLocation))]
public static class MapTaskIconFixPatch
{
    public static bool Prefix(MapTaskOverlay __instance, [HarmonyArgument(0)] PlayerTask task)
    {
        var locations = task.Locations;
        for (int i = 0; i < locations.Count; i++)
        {
            Vector3 pos = locations[i] / ShipStatus.Instance.MapScale;
            pos.z = -1f;
            var icon = __instance.icons.Get<PooledMapIcon>();
            icon.transform.localScale = new Vector3(icon.NormalSize, icon.NormalSize, icon.NormalSize);
            if (PlayerTask.TaskIsEmergency(task))
            {
                icon.rend.color = Color.red;
                icon.alphaPulse.enabled = true;
                icon.rend.material.SetFloat("_Outline", 1f);
            }
            else icon.rend.color = Color.yellow;
            icon.name = task.name;
            icon.lastMapTaskStep = task.TaskStep;
            icon.transform.localPosition = pos;
            if (task.TaskStep > 0)
            {
                icon.alphaPulse.enabled = true;
                icon.rend.material.SetFloat("_Outline", 1f);
            }
            var key = $"{task.name}{i}";
            for (int n = 0; __instance.data.ContainsKey(key); n++) key = $"{task.name}{i}_{n}";
            __instance.data.Add(key, icon);
        }
        return false;
    }
}

/// <summary>自分がタスクを終えた時、マップを開いていれば印を作り直す (同じタスクのもう片方の印を消すため)</summary>
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CompleteTask))]
public static class MapTaskIconRefreshPatch
{
    public static void Postfix(PlayerControl __instance)
    {
        try
        {
            if (!__instance.AmOwner || MapBehaviour.Instance == null) return;
            var overlay = MapBehaviour.Instance.taskOverlay;
            if (overlay == null || !overlay.gameObject.activeInHierarchy) return;
            overlay.Hide();
            overlay.Show();
        }
        catch (System.Exception ex) { Logger.Swallowed(ex); }
    }
}
