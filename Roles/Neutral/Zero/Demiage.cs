using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// ディミアージュ / Demiage (TOH_Zero・キル陣営)
/// 「世界に新たな命を授けよう」
/// ・創造 (キルボタン): 相手をクリーチャーにする (キルはしない)。クリーチャーが生きている間は作れない。設定の回数まで
/// ・命令 (ファントムのボタン・透明にはならない): クリーチャーを覚醒させる
/// ・クリーチャーが近くにいると、視界が真っ暗になる
/// ・勝利: 生きている非キル陣営の数が、自陣営 (ディミアージュ・クリーチャー) の数以下になる。インポスターなどほかのキル陣営が残っている間は勝てない
/// ・クリーチャーがいなくてディミアージュだけの時は、ほかのキル陣営がいなくなったら試合が終わる (キルできないため)
/// ・ディミアージュが死ぬと、クリーチャーも死ぬ
/// クリーチャーの設定もここに置く (クリーチャーは設定画面に出さない)
/// </summary>
public sealed class Demiage : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Demiage),
            player => new Demiage(player),
            CustomRoles.Demiage,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 3100,
            SetupOptionItem,
            "ディミアージュ",
            "#9b59d0",
            isDesyncImpostor: true,
            countType: CountTypes.Demiage
        );
    public Demiage(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        createLeft = OptionCreateMax.GetInt();
        creatureId = byte.MaxValue;
        Instances.Add(this);
    }
    public override void OnDestroy() => Instances.Remove(this);
    public static readonly List<Demiage> Instances = new();

    private static OptionItem OptionCreateCooldown, OptionCreateMax, OptionCommandCooldown;
    public static OptionItem OptionCreatureKillCooldown, OptionAwakenKillCooldown, OptionAwakenSpeed, OptionAwakenKills;
    private static OptionItem OptionCanVent;
    public static OptionItem OptionCreatureCanVent;
    enum OptionName
    {
        DemiageCreateCooldown,
        DemiageCreateMax,
        DemiageCommandCooldown,
        CreatureKillCooldown,
        CreatureAwakenKillCooldown,
        CreatureAwakenSpeed,
        CreatureAwakenKills,
        DemiageCanVent,
        CreatureCanVent,
    }
    private static void SetupOptionItem()
    {
        OptionCreateCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.DemiageCreateCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCreateMax = IntegerOptionItem.Create(RoleInfo, 11, OptionName.DemiageCreateMax, new(0, 15, 1), 2, false)
            .SetValueFormat(OptionFormat.Times);
        OptionCommandCooldown = FloatOptionItem.Create(RoleInfo, 12, OptionName.DemiageCommandCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCreatureKillCooldown = FloatOptionItem.Create(RoleInfo, 13, OptionName.CreatureKillCooldown, new(0f, 180f, 0.5f), 40f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionAwakenKillCooldown = FloatOptionItem.Create(RoleInfo, 14, OptionName.CreatureAwakenKillCooldown, new(0f, 180f, 0.5f), 0f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionAwakenSpeed = FloatOptionItem.Create(RoleInfo, 15, OptionName.CreatureAwakenSpeed, new(1f, 3f, 0.25f), 1.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionAwakenKills = IntegerOptionItem.Create(RoleInfo, 16, OptionName.CreatureAwakenKills, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 17, OptionName.DemiageCanVent, false, false);
        OptionCreatureCanVent = BooleanOptionItem.Create(RoleInfo, 18, OptionName.CreatureCanVent, false, false);
    }

    /// <summary>あと何回作れるか</summary>
    private int createLeft;
    /// <summary>今のクリーチャー (いなければ byte.MaxValue)</summary>
    public byte creatureId;
    private float createReadyAt;
    private bool dark;
    private float darkCheckAt;
    /// <summary>クリーチャーと、この距離より近いと視界が真っ暗になる</summary>
    public const float DarkRange = 2.5f;

    public PlayerControl Creature
    {
        get
        {
            var c = creatureId == byte.MaxValue ? null : Utils.GetPlayerById(creatureId);
            return c != null && c.IsAlive() && c.Is(CustomRoles.Creature) ? c : null;
        }
    }

    // ───── 創造 (キルボタン) ─────
    private bool CanCreate => Player.IsAlive() && createLeft > 0 && Creature == null;
    public bool CanUseKillButton() => CanCreate;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    // 作れない間は、押せないほど長い待ちにしておく (本人の画面のキルボタンは消せない)
    public float CalculateKillCooldown() => CanCreate ? OptionCreateCooldown.GetFloat() : 999f;
    public bool OverrideKillButtonText(out string text)
    {
        text = "創造";
        return true;
    }
    private void RestartCreateCooldown()
    {
        createReadyAt = Time.time + CalculateKillCooldown();
        Player.SetKillCooldown(ForceProtect: true);
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        info.DoKill = false;
        var target = info.AttemptTarget;
        if (!CanCreate || target == null || !target.IsAlive() || target.Is(CustomRoles.Creature)) return;
        createLeft--;
        creatureId = target.PlayerId;
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} をクリーチャーにした (残り {createLeft} 回)", nameof(Demiage));
        Neutral.Creature.Make(Player, target);
        RestartCreateCooldown();
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── 命令 (ファントムのボタン。透明にはしない) ─────
    public override string GetAbilityButtonText() => "命令";
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        // ボタンを元に戻すとキルクールも数え直されるので、創造の残りの待ち時間をそのまま入れ直す
        killCooldown = CanCreate ? Mathf.Max(0.01f, createReadyAt - Time.time) : 999f;
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        if (Creature?.GetRoleClass() is Neutral.Creature c && !c.Awakened)
        {
            Logger.Info($"{Player.GetNameWithRole()} : クリーチャーに命令 (覚醒)", nameof(Demiage));
            c.Awaken();
        }
        return false;
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = OptionCommandCooldown.GetFloat();
        opt.SetVision(false);
        if (dark) Darken(opt);
    }
    public static void Darken(IGameOptions opt)
    {
        opt.SetFloat(FloatOptionNames.CrewLightMod, 0f);
        opt.SetFloat(FloatOptionNames.ImpostorLightMod, 0f);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask) return;
        if (Time.time < darkCheckAt) return;
        darkCheckAt = Time.time + 0.25f;
        var c = Creature;
        var now = Player.IsAlive() && c != null && Vector2.Distance(Player.GetTruePosition(), c.GetTruePosition()) < DarkRange;
        if (now == dark) return;
        dark = now;
        Player.MarkDirtySettings();
    }

    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(createLeft > 0 ? RoleInfo.RoleColor : Color.gray, $"({createLeft})");

    /// <summary>ディミアージュからはクリーチャーに印が見える</summary>
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return seer == Player && seen.PlayerId == creatureId && seen.IsAlive() ? Utils.ColorString(Neutral.Creature.RoleInfo.RoleColor, "◈") : "";
    }

    // ───── 死亡・役職が変わった時 ─────
    /// <summary>誰かが死んだ時 (キル・追放)。ディミアージュが死んだらクリーチャーも死ぬ。クリーチャーが死んだら、また作れるようにする</summary>
    public static void OnPlayerDead(byte deadId, bool isMeeting)
    {
        if (!AmongUsClient.Instance.AmHost || Instances.Count == 0) return;
        foreach (var d in Instances.ToArray())
        {
            if (d.Player == null) continue;
            if (d.Player.PlayerId == deadId) Neutral.Creature.KillFollower(d.creatureId, isMeeting);
            else if (d.creatureId == deadId)
            {
                d.creatureId = byte.MaxValue;
                if (d.Player.IsAlive() && !isMeeting) d.RestartCreateCooldown();
                Utils.NotifyRoles(SpecifySeer: d.Player);
            }
        }
    }
    public override void AfterMeetingTasks()
    {
        dark = false;
        if (Player.IsAlive()) RestartCreateCooldown();
    }

    // ───── 勝ち負け ─────
    /// <summary>ディミアージュ陣営にキルできる人 (クリーチャー) が生きているか</summary>
    public static bool TeamCanKill => Main.AllAlivePlayerControls.Any(pc => pc.Is(CustomRoles.Creature));
}
