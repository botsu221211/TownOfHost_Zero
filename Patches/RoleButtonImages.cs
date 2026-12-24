using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY;

/// <summary>
/// 役職専用のボタンの絵。自分の役職に合わせて、キル・能力・ペットのボタンの絵を差し替える。
/// MOD を入れている人(ホストを含む)の画面だけで変わる。役職が合わなくなったら元の絵に戻す
/// </summary>
[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class RoleButtonImages
{
    private enum Slot { Kill, Ability, Pet }

    /// <summary>役職ごとの (ボタン, 画像ファイル)</summary>
    private static readonly Dictionary<CustomRoles, (Slot slot, string file)[]> Images = new()
    {
        // 画像は Resources/Button/ に置く(Cafuelatte さんが整理)
        [CustomRoles.Sheriff] = new[] { (Slot.Kill, "Button.SheriffKill.png") },
        [CustomRoles.SillySheriff] = new[] { (Slot.Kill, "Button.SheriffKill.png") },
        [CustomRoles.MasterSheriff] = new[] { (Slot.Kill, "Button.SheriffKill.png") },
        [CustomRoles.Sniper] = new[] { (Slot.Ability, "Button.SniperAbility.png") },
        [CustomRoles.SerialKiller] = new[] { (Slot.Ability, "Button.SerialKillerAbility.png") },
        [CustomRoles.Charger] = new[] { (Slot.Kill, "Button.ChargerKill.png") },
        [CustomRoles.BountyHunter] = new[] { (Slot.Ability, "Button.BountyHunterAbility.png") },
        [CustomRoles.Arsonist] = new[] { (Slot.Kill, "Button.ArsonistKill.png"), (Slot.Pet, "Button.ArsonistPet.png") },
        [CustomRoles.CharismaStar] = new[] { (Slot.Ability, "Button.CharisMastarAbility.png") },
        [CustomRoles.Penguin] = new[] { (Slot.Ability, "Button.Timer.png") },
        [CustomRoles.MadConnecter] = new[] { (Slot.Kill, "Button.MadConnecterKill.png") },
        [CustomRoles.EvilAnt] = new[] { (Slot.Ability, "Button.EvilAntAbility.png") },
        [CustomRoles.Santa] = new[] { (Slot.Kill, "Button.SantaKill.png") },
        [CustomRoles.Jackal] = new[] { (Slot.Kill, "Button.JackalKill.png"), (Slot.Ability, "Button.JackalAbility.png") },
        [CustomRoles.Stefinder] = new[] { (Slot.Kill, "Button.StefinderKill.png") },
        [CustomRoles.Bestie] = new[] { (Slot.Kill, "Button.BestieKill.png") },
        [CustomRoles.Ballooner] = new[] { (Slot.Ability, "Button.BalloonerAbility.png") }, // TownOfHost-K の絵
        [CustomRoles.Knockouter] = new[] { (Slot.Ability, "Button.KnockouterAbility.png") }, // ファントムに絵を入れないと赤い絵になる
        [CustomRoles.WaveCannon] = new[] { (Slot.Ability, "Button.WaveCannon.png") },
        [CustomRoles.WaveCannonJackal] = new[] { (Slot.Kill, "Button.JackalKill.png"), (Slot.Ability, "Button.JWaveCannonAbility.png") },
        [CustomRoles.MadLaser] = new[] { (Slot.Ability, "Button.MadLaserAbility.png") },
        [CustomRoles.GingerMan] = new[] { (Slot.Kill, "Button.GingerManKill.png") },
        [CustomRoles.Archivist] = new[] { (Slot.Kill, "Button.ArchivistKill.png") },
    };

    // ボタンごとの元の絵(差し替える前の絵)
    private static readonly Dictionary<Slot, Sprite> originals = new();
    // ボタンごとの元のマテリアル (ファントムのボタンは色の変わるマテリアルなので、差し替えた絵が変色する)
    private static readonly Dictionary<Slot, Material> originalMats = new();
    // 差し替えた絵(画像ファイルとボタンの大きさごと)
    private static readonly Dictionary<string, Sprite> cache = new();

    public static void Postfix(HudManager __instance)
    {
        try
        {
            var pc = PlayerControl.LocalPlayer;
            (Slot slot, string file)[] wanted = null;
            if (pc != null && AmongUsClient.Instance.IsGameStarted && !GameStates.IsLobby)
                Images.TryGetValue(pc.GetCustomRole(), out wanted);

            // ボタンのマテリアルは絵の明るさで色を塗り替える (キルボタンも同じ) ので、差し替えた絵は普通の絵のマテリアルで描く
            var plain = PlainMaterial();
            Apply(__instance.KillButton, Slot.Kill, wanted, plain);
            Apply(__instance.AbilityButton, Slot.Ability, wanted, plain);
            Apply(__instance.PetButton, Slot.Pet, wanted, plain);
        }
        catch (System.Exception ex)
        {
            Logger.Exception(ex, nameof(RoleButtonImages));
        }
    }

    private static void Apply(ActionButton button, Slot slot, (Slot slot, string file)[] wanted, Material plain)
    {
        if (button == null || button.graphic == null) return;
        string file = null;
        if (wanted != null)
            foreach (var w in wanted)
                if (w.slot == slot) file = w.file;

        var current = button.graphic.sprite;
        var isOurs = current != null && current.name.StartsWith("ZeroButton_");
        if (file == null)
        {
            // 役職が合わなくなったら元の絵に戻す
            if (isOurs && originals.TryGetValue(slot, out var original) && original != null)
                button.graphic.sprite = original;
            if (isOurs && originalMats.TryGetValue(slot, out var mat) && mat != null)
                button.graphic.material = mat;
            return;
        }

        if (!isOurs) originals[slot] = current; // バニラが絵を入れ直したら、それを元の絵として覚え直す
        var baseSprite = originals.TryGetValue(slot, out var o) ? o : null;
        var sprite = Load(file, baseSprite);
        if (sprite == null)
        {
            Logger.Warn($"{slot} のボタンの絵 {file} を読み込めませんでした", nameof(RoleButtonImages));
            return;
        }
        if (current != sprite)
        {
            // キルボタンと同じ (色の変わらない) マテリアルにする。元のマテリアルは役職が変わった時に戻す
            if (plain != null && !isOurs)
            {
                originalMats[slot] = button.graphic.material;
                Logger.Info($"{slot} のボタンのマテリアル {button.graphic.sharedMaterial?.name} ({button.graphic.sharedMaterial?.shader?.name}) → 普通の絵の {plain.name}", nameof(RoleButtonImages));
                button.graphic.material = plain;
            }
            button.graphic.sprite = sprite;
            Logger.Info($"{slot} のボタンの絵を {file} にしました", nameof(RoleButtonImages));
        }
        // 使える時は色と灰色化を使える状態に揃え、使えない時は灰色に戻す
        var pc = PlayerControl.LocalPlayer;
        bool usable = pc != null && pc.IsAlive() && GameStates.IsInTask && IsUsable(pc, slot);
        // 普通の絵のマテリアルには灰色化が無いので、使えない時は暗い灰色をかける
        button.graphic.color = usable ? Palette.EnabledColor : new Color(0.35f, 0.35f, 0.35f, 0.75f);
        if (button.graphic.material.HasProperty(DesatId)) button.graphic.material.SetFloat(DesatId, usable ? 0f : 1f);
    }

    private static Material plainMaterial;
    /// <summary>普通の絵 (SpriteRenderer の初めのまま) のマテリアル</summary>
    private static Material PlainMaterial()
    {
        if (plainMaterial != null) return plainMaterial;
        var temp = new GameObject("ZeroTempSprite");
        plainMaterial = new Material(temp.AddComponent<SpriteRenderer>().sharedMaterial);
        plainMaterial.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        Object.Destroy(temp);
        return plainMaterial;
    }

    // そのボタンが今使えるかどうか (キルは役職の判定、能力とペットは生きていれば使える扱い)
    private static bool IsUsable(PlayerControl pc, Slot slot)
    {
        if (slot != Slot.Kill) return true;
        return pc.GetRoleClass() is IKiller k ? k.CanUseKillButton() : false;
    }

    private static readonly int DesatId = Shader.PropertyToID("_Desat");

    // 元の絵と同じ大きさになるように読み込む
    private static Sprite Load(string file, Sprite baseSprite)
    {
        var width = baseSprite != null ? baseSprite.bounds.size.x : 1.15f;
        var key = $"{file}@{width:0.000}";
        if (cache.TryGetValue(key, out var cached) && cached != null) return cached;
        var tex = ZeroSettingUI.LoadSprite(file, 100f)?.texture;
        if (tex == null) return null;
        var ppu = tex.width / Mathf.Max(width, 0.1f);
        var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
        sprite.name = $"ZeroButton_{file}";
        sprite.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        cache[key] = sprite;
        return sprite;
    }
}
