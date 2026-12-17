using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// ボマー / Bomber (ExtremeRoles から移植・ファントム置き換えのインポスター)
///   ファントムボタン = 爆弾設置: キル範囲の中で一番近いクルーに爆弾を仕掛ける (透明にはならない)
///     設置が終わるまで「設置時間」かかり、終わると爆弾のカウントダウンが始まる (最小〜最大の間でランダム。会議中は止まる)
///     爆発: 爆弾を付けられた人を中心に、範囲の中のクルーは設定の確率で死ぬ (爆弾を付けられた本人は必ず死ぬ)。
///           インポスターは必ず生き残る。ただしボマー本人は巻き込まれる (クルーと同じ確率)
///     爆弾を付けられた人か、ボマーが死ぬと、爆弾は爆発しない
///   設定: 自分だけの視界・キルクール・キル範囲 (スマッシャーと同じ)
///   ExtremeRoles のボディーガード (守られたクルーの代わりに死ぬ) は Zero に無いので、その決まりは無し
/// </summary>
public sealed class Bomber : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Bomber),
            player => new Bomber(player),
            CustomRoles.Bomber,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3600,
            SetupOptionItem,
            "ボマー"
        );
    public Bomber(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        bombsLeft = OptionBombCount.GetInt();
    }

    private static OptionItem OptionHasVision, OptionVision, OptionVisionAffected;
    private static OptionItem OptionHasKillCooldown, OptionKillCooldown;
    private static OptionItem OptionHasKillRange, OptionKillRange;
    private static OptionItem OptionBombCooldown, OptionPlantTime, OptionBombCount, OptionBlastRange, OptionDeathChance, OptionTimerMin, OptionTimerMax;
    private static readonly string[] KillRanges = { "SmasherKillRangeShort", "SmasherKillRangeNormal", "SmasherKillRangeLong" };
    enum OptionName
    {
        BomberHasVision,
        BomberVision,
        BomberVisionAffected,
        BomberHasKillCooldown,
        BomberHasKillRange,
        BomberKillRange,
        BomberBombCooldown,
        BomberPlantTime,
        BomberBombCount,
        BomberBlastRange,
        BomberDeathChance,
        BomberTimerMin,
        BomberTimerMax,
    }
    private static void SetupOptionItem()
    {
        OptionHasVision = BooleanOptionItem.Create(RoleInfo, 10, OptionName.BomberHasVision, false, false);
        OptionVision = FloatOptionItem.Create(RoleInfo, 11, OptionName.BomberVision, new(0.25f, 5f, 0.25f), 1.5f, false, OptionHasVision)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionVisionAffected = BooleanOptionItem.Create(RoleInfo, 12, OptionName.BomberVisionAffected, false, false, OptionHasVision);
        OptionHasKillCooldown = BooleanOptionItem.Create(RoleInfo, 13, OptionName.BomberHasKillCooldown, false, false);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 14, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false, OptionHasKillCooldown)
            .SetValueFormat(OptionFormat.Seconds);
        OptionHasKillRange = BooleanOptionItem.Create(RoleInfo, 15, OptionName.BomberHasKillRange, false, false);
        OptionKillRange = StringOptionItem.Create(RoleInfo, 16, OptionName.BomberKillRange, KillRanges, 1, false, OptionHasKillRange);
        OptionBombCooldown = FloatOptionItem.Create(RoleInfo, 17, OptionName.BomberBombCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionPlantTime = FloatOptionItem.Create(RoleInfo, 18, OptionName.BomberPlantTime, new(0f, 30f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionBombCount = IntegerOptionItem.Create(RoleInfo, 19, OptionName.BomberBombCount, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionBlastRange = FloatOptionItem.Create(RoleInfo, 20, OptionName.BomberBlastRange, new(0.25f, 5f, 0.25f), 1.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionDeathChance = IntegerOptionItem.Create(RoleInfo, 21, OptionName.BomberDeathChance, new(0, 100, 5), 50, false)
            .SetValueFormat(OptionFormat.Percent);
        OptionTimerMin = FloatOptionItem.Create(RoleInfo, 22, OptionName.BomberTimerMin, new(1f, 120f, 0.5f), 10f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionTimerMax = FloatOptionItem.Create(RoleInfo, 23, OptionName.BomberTimerMax, new(1f, 120f, 0.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    private sealed class Bomb
    {
        public byte TargetId;
        /// <summary>設置が終わるまでの残り秒 (0 以下 = 設置済み)</summary>
        public float PlantLeft;
        /// <summary>爆発までの残り秒 (設置が終わってから数える。会議中は止まる)</summary>
        public float FuseLeft;
    }
    private readonly List<Bomb> bombs = new();
    private int bombsLeft;
    /// <summary>キルボタンが使えるようになる時刻 (ホストで数える。ボタンを押した後にキルボタンの待ちを戻すのに使う。負 = まだ分からない)</summary>
    private float killReadyAt = -1f;

    private static float BaseKillCooldown => OptionHasKillCooldown.GetBool() ? OptionKillCooldown.GetFloat() : Options.DefaultKillCooldown;
    public float CalculateKillCooldown() => BaseKillCooldown;
    private float KillRange => NormalGameOptionsV12.KillDistances[Mathf.Clamp(
        OptionHasKillRange.GetBool() ? OptionKillRange.GetValue() : Main.NormalOptions.KillDistance, 0, 2)];
    /// <summary>爆発の範囲 (倍率 1 = 普通のキル範囲くらい)</summary>
    private static float BlastRadius => OptionBlastRange.GetFloat();

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = OptionBombCooldown.GetFloat();
        AURoleOptions.PhantomDuration = 1f;
        if (OptionHasVision.GetBool())
        {
            // 視界効果 (停電など) を受ける = クルーと同じ視界の扱い
            bool affected = OptionVisionAffected.GetBool();
            opt.SetVision(!affected);
            opt.SetFloat(affected ? FloatOptionNames.CrewLightMod : FloatOptionNames.ImpostorLightMod, OptionVision.GetFloat());
        }
        if (OptionHasKillRange.GetBool())
            opt.SetInt(Int32OptionNames.KillDistance, OptionKillRange.GetValue());
    }

    public override void AfterMeetingTasks() => killReadyAt = Time.time + CalculateKillCooldown();
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.CanKill && info.DoKill) killReadyAt = Time.time + CalculateKillCooldown();
    }
    private float KillCooldownLeft()
        => Player.AmOwner ? Mathf.Max(0f, Player.killTimer)
            : killReadyAt < 0f ? CalculateKillCooldown() : Mathf.Max(0f, killReadyAt - Time.time);

    // ───── 爆弾設置 (ファントムのボタン) ─────
    public override string GetAbilityButtonText() => "爆弾設置";
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルボタンの待ちはさわらない
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        killReadyAt = Time.time + KillCooldownLeft();
        KeepKillCooldown();
        if (bombsLeft <= 0) return false;
        var me = Player.GetTruePosition();
        var target = Main.AllAlivePlayerControls
            .Where(p => p != Player && !CustomNetObject.Is(p) && !p.inVent
                && p.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor
                && bombs.All(b => b.TargetId != p.PlayerId)
                && Vector2.Distance(me, p.GetTruePosition()) <= KillRange
                && !PhysicsHelpers.AnythingBetween(me, p.GetTruePosition(), Constants.ShipAndObjectsMask, false))
            .OrderBy(p => Vector2.Distance(me, p.GetTruePosition()))
            .FirstOrDefault();
        if (target == null) return false;

        bombsLeft--;
        canResetAbilityCooldown = true;
        bombs.Add(new Bomb { TargetId = target.PlayerId, PlantLeft = OptionPlantTime.GetFloat() });
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} に爆弾を設置しはじめた (残り {bombsLeft} 回)", nameof(Bomber));
        Utils.NotifyRoles(SpecifySeer: Player);
        return false;
    }

    /// <summary>ファントムのボタンの後、本人の画面でキルクールが 0 になるので、押す前の残りを入れ直す (スマッシャーと同じ)</summary>
    private void KeepKillCooldown()
    {
        _ = new LateTask(() =>
        {
            if (Player == null || !Player.IsAlive() || !GameStates.IsInTask) return;
            var left = killReadyAt - Time.time;
            if (left <= 0.3f) return;
            Player.SetKillCooldown(left);
        }, VanishCancelAppearDelay + 0.3f, "Bomber.KeepKillCooldown");
    }

    // ───── 爆弾のカウントダウン ─────
    private float lastTick;
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        var now = Time.time;
        var dt = lastTick > 0f ? now - lastTick : 0f;
        lastTick = now;
        if (killReadyAt < 0f && GameStates.IsInTask)
            killReadyAt = now + (Options.FixFirstKillCooldown.GetBool() ? CalculateKillCooldown() : 10f);
        if (bombs.Count == 0 || !GameStates.IsInTask || GameStates.IsMeeting) return;

        foreach (var b in bombs.ToArray())
        {
            var target = Utils.GetPlayerById(b.TargetId);
            // 付けた人かボマーが死んだら、爆弾は爆発しない
            if (!Player.IsAlive() || target == null || !target.IsAlive() || target.Data.Disconnected)
            {
                bombs.Remove(b);
                Logger.Info($"爆弾を解除 ({(Player.IsAlive() ? "爆弾を付けた人" : "ボマー")}が死んだ)", nameof(Bomber));
                Utils.NotifyRoles(SpecifySeer: Player);
                continue;
            }
            if (b.PlantLeft > 0f)
            {
                b.PlantLeft -= dt;
                if (b.PlantLeft > 0f) continue;
                var min = Mathf.Min(OptionTimerMin.GetFloat(), OptionTimerMax.GetFloat());
                var max = Mathf.Max(OptionTimerMin.GetFloat(), OptionTimerMax.GetFloat());
                b.FuseLeft = min + (float)IRandom.Instance.Next(1001) / 1000f * (max - min);
                Logger.Info($"{target.GetNameWithRole()} の爆弾の設置が終わった ({b.FuseLeft:0.0} 秒後に爆発)", nameof(Bomber));
                Utils.NotifyRoles(SpecifySeer: Player);
                continue;
            }
            b.FuseLeft -= dt;
            if (b.FuseLeft > 0f) continue;
            bombs.Remove(b);
            Explode(target);
        }
    }

    private void Explode(PlayerControl center)
    {
        var pos = center.GetTruePosition();
        var chance = OptionDeathChance.GetInt();
        Logger.Info($"{center.GetNameWithRole()} の爆弾が爆発 (範囲 {BlastRadius}・確率 {chance}%)", nameof(Bomber));
        var victims = new List<PlayerControl>();
        foreach (var pc in Main.AllAlivePlayerControls.ToArray())
        {
            if (CustomNetObject.Is(pc) || pc.inVent) continue;
            if (pc.PlayerId != center.PlayerId && Vector2.Distance(pos, pc.GetTruePosition()) > BlastRadius) continue;
            // インポスターは必ず生き残る (ボマー本人は巻き込まれる)
            if (pc.PlayerId != Player.PlayerId && pc.GetCustomRole().GetCustomRoleTypes() == CustomRoleTypes.Impostor) continue;
            // 爆弾を付けられた本人は必ず死ぬ。ほかは確率
            if (pc.PlayerId != center.PlayerId && IRandom.Instance.Next(100) >= chance) continue;
            victims.Add(pc);
        }
        // 爆発の光 (範囲の中の人に)
        foreach (var pc in Main.AllAlivePlayerControls)
            if (!CustomNetObject.Is(pc) && Vector2.Distance(pos, pc.GetTruePosition()) <= BlastRadius + 1f) pc.KillFlash();
        foreach (var pc in victims)
        {
            if (!pc.IsAlive()) continue;
            PlayerState.GetByPlayerId(pc.PlayerId).DeathReason = CustomDeathReason.Bombed;
            pc.SetRealKiller(Player);
            pc.RpcMurderPlayer(pc);
            Logger.Info($"{pc.GetNameWithRole()} : 爆発で死亡", nameof(Bomber));
        }
        Utils.NotifyRoles(ForceLoop: true);
    }

    public override void OnStartMeeting() => lastTick = 0f;

    // ───── 表示 ─────
    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(bombsLeft > 0 ? Palette.ImpostorRed : Color.gray, $"[{bombsLeft}]");
    /// <summary>ボマーからは、爆弾を付けた人に印が見える (設置中は ○・設置済みは ●)</summary>
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seer != Player || isForMeeting) return "";
        var b = bombs.FirstOrDefault(x => x.TargetId == seen.PlayerId);
        if (b == null) return "";
        return Utils.ColorString(new Color32(255, 140, 0, 255), b.PlantLeft > 0f ? "○" : "●");
    }
}
