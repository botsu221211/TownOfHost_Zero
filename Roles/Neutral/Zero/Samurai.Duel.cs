using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Crewmate;

namespace TownOfHostY.Roles.Neutral;

/// <summary>
/// サムライの立ち合いの細かい動き (MoreRolesPlus の Duel*.cs・Samurai.Clash/Tongue/Beam.cs に寄せたもの)。
/// ホストMODなので、ゲストの画面に出せる物 (名前の文字・盾の演出と音・瞬間移動・速さ) だけで作る:
///   入りの幕     立ち合いが始まると、二人の画面に「VS」→「FIGHT!」
///   のけぞり     強い当たり (威力 30 以上) で、斬られた人が斬られた向きへ弾き飛ばされる
///   駆け抜け     溜めた居合 (2 段以上) の後、斬った向きへ駆け抜ける
///   舌の一撃     立ち合い中のキルボタンを持つ人は、キルボタンでサムライを打つ (キルの待ちは短くなり、サムライ以外はキルできない)
///   口で受ける   サムライの斬りが届く前 (ParryWindow 秒) にキルボタンを押すと、刀を受けて弾く (サムライは少し振れない)
///   回避         立ち合い中のキルボタンを持つ人は、ペットで飛び退く (2 回分まで溜まる・少しの間当たらない)
///   武装         キルボタンを持たない人は、立ち合いの間だけ自分の画面でインポスターになり、キルボタンで打つ (Zero オリジナル)
///   反撃         ホストはインポスターにできないので、キルボタンを持たないホストだけはペットでサムライを打つ
///   弾き合い     サムライ同士の斬りが重なると、どちらにも当たらず二人とも弾かれる。続くと鍔迫り合い (キルボタンの連打勝負)
///   光線を受ける 抜刀中で気のあるサムライは、波動砲のビームを刀で受ける (気を使って後ろへ押される)
///   影           立ち合いの外の人の画面では、立ち合っている人の名前が隠れる (誰が戦っているか分からない)
///   刀の音       刀を振るたびに、サムライと近くの人の画面で盾の音と光 (キルボタンを持つ人の画面には出さない・キルの待ちが戻るため)
/// </summary>
public sealed partial class Samurai
{
    /******** 数字 ********/
    private const float IntroVs = 0.8f, IntroEnd = 1.5f;
    private const float ClashWindow = 0.3f, ParryWindow = 0.35f, ParryStun = 1.0f;
    private const int TongueDamage = 25;
    private const float TongueCooldown = 2.5f;
    private const int DodgeMaxStock = 2;
    private const float DodgeRecharge = 3f, DodgeGap = 0.4f, DodgeDistance = 1.5f, DodgeInvuln = 0.5f;
    private const float ClashCost = 15f, ClashPush = 0.8f, BindChain = 2f, BindTime = 3f;
    private const int BindLoserDamage = 40;
    private const float BeamCost = 40f, BeamPush = 1.2f;
    private const float SoundRange = 6f;
    private const float DashThroughCharge = 0.66f, DashThroughDistance = 1.2f;

    /******** 状態 (会議・試合の始めで全部消す) ********/
    /// <summary>入りの幕を出し始めた時刻 (二人とも)</summary>
    private static readonly Dictionary<byte, float> IntroAt = new();
    /// <summary>届くのを待っている斬り (受けられる・弾き合える相手への斬り)</summary>
    private static readonly List<PendingHit> Pending = new();
    private sealed class PendingHit
    {
        public Samurai By;
        public byte Target;
        public int Damage;
        public Vector2 Dir;
        public bool Cancelled;
    }
    /// <summary>回避: 溜まっている回数 (時刻 at の時の数) と、最後に飛び退いた時刻・当たらない時刻</summary>
    private static readonly Dictionary<byte, (float stock, float at)> DodgeStock = new();
    private static readonly Dictionary<byte, float> DodgeLast = new();
    private static readonly Dictionary<byte, float> DodgeUntil = new();
    /// <summary>舌の一撃でキルの待ちを短くした人 (立ち合いが終わったらキルの待ちを最初から数え直す)</summary>
    private static readonly HashSet<byte> TongueUsers = new();
    /// <summary>弾き合った二人 → 時刻 (続けて弾き合うと鍔迫り合い)</summary>
    private static readonly Dictionary<(byte, byte), float> LastClash = new();
    /// <summary>鍔迫り合い (同時に 1 組だけ)</summary>
    private static BindState bind;
    private sealed class BindState
    {
        public Samurai A, B;
        public int CountA, CountB;
        public System.Action Restore;
    }

    private static void ClearDuelExtras()
    {
        IntroAt.Clear();
        foreach (var p in Pending) p.Cancelled = true;
        Pending.Clear();
        DodgeStock.Clear();
        DodgeLast.Clear();
        DodgeUntil.Clear();
        TongueUsers.Clear();
        LastClash.Clear();
        bind?.Restore?.Invoke();
        bind = null;
        if (GameStates.IsInTask) DisarmAll("立ち合いを全部畳んだ");
        ArmedFighters.Clear();
    }

    /// <summary>名前を作り直し続ける必要があるか (波動砲の AnyActive から。立ち合い中は外の人の画面で名前を隠すため)</summary>
    public static bool NamesActive => UltActive || Duels.Count > 0 || IntroAt.Count > 0;

    /******** 入りの幕 ********/
    private static void OnDuelStarted(byte a, byte b)
    {
        // キルボタンを持つ側は、立ち合いの間キルボタンが舌になる: キルの待ちを短くする (サムライ以外はキルできない・終わったら数え直す)
        // ペットで能力を使う役職の人は、立ち合いの間だけインポスターにして、キルボタンで戦えるようにする
        foreach (var id in new[] { a, b })
        {
            var pc = Utils.GetPlayerById(id);
            if (pc == null || !pc.IsAlive() || pc.GetRoleClass() is Samurai) continue;
            if (ShouldArm(pc)) Arm(pc);
            if (!HasKillTimer(pc)) continue;
            TongueUsers.Add(id);
            SetFighterCooldown(pc);
        }
        // 必殺技の最中に入った立ち合い (すぐ倒れる) は幕を出さない
        if (Instances.Any(s => s.ultRunning)) { Utils.NotifyRoles(ForceLoop: true); return; }
        var now = Time.time;
        IntroAt[a] = now;
        IntroAt[b] = now;
        Utils.NotifyRoles(ForceLoop: true); // 外の人の画面で名前を隠す・二人に幕を出す
        void Refresh(bool end)
        {
            foreach (var id in new[] { a, b })
            {
                if (!IntroAt.TryGetValue(id, out var at) || at != now) continue;
                if (end) IntroAt.Remove(id);
                var pc = Utils.GetPlayerById(id);
                if (pc != null && GameStates.IsInTask) Utils.NotifyRoles(SpecifySeer: pc);
            }
        }
        _ = new LateTask(() => Refresh(false), IntroVs, "Samurai.IntroFight");
        _ = new LateTask(() => Refresh(true), IntroEnd, "Samurai.IntroEnd");
    }

    private static void OnDuelEnded((byte, byte) key)
    {
        foreach (var id in new[] { key.Item1, key.Item2 })
        {
            if (InDuel(id)) continue;
            DodgeStock.Remove(id);
            DodgeUntil.Remove(id);
            // 立ち合いの間だけインポスターにしていた人は元の役職に戻す (キルの待ちの数え直しもいらない)
            if (ArmedFighters.ContainsKey(id)) { TongueUsers.Remove(id); Disarm(id, "立ち合いが終わった"); continue; }
            // 舌の一撃で短くしたキルの待ちを、普通の長さで数え直す
            if (TongueUsers.Remove(id))
            {
                var pc = Utils.GetPlayerById(id);
                if (pc != null && pc.IsAlive()) pc.SetKillCooldown();
            }
        }
        if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true);
    }

    /// <summary>
    /// 立ち合いの名前: 本人の画面には入りの幕、立ち合いの外の人の画面では立ち合っている人の名前を隠す (影)
    /// </summary>
    private static bool TryGetDuelName(PlayerControl seer, PlayerControl target, out string name)
    {
        name = null;
        if (seer == null || target == null) return false;
        if (seer.PlayerId == target.PlayerId)
        {
            if (!IntroAt.TryGetValue(seer.PlayerId, out var at) || !seer.IsAlive()) return false;
            var t = Time.time - at;
            if (t >= IntroEnd) return false;
            if (t >= IntroVs)
            {
                name = "<size=450%><color=#ff4d4d><b>FIGHT!</b></color></size>";
                return true;
            }
            var foe = Duels.Keys.Where(k => k.Item1 == seer.PlayerId || k.Item2 == seer.PlayerId)
                .Select(k => k.Item1 == seer.PlayerId ? k.Item2 : k.Item1)
                .Select(Utils.GetPlayerById).FirstOrDefault(p => p != null);
            var foeName = foe == null ? "？？？" : NameIn(foe);
            name = $"<size=170%>{NameIn(seer)}</size> <size=450%><color=#ffd84d><b>VS</b></color></size> <size=170%>{foeName}</size>";
            return true;
        }
        // 影: 自分の入っていない立ち合いの人は、名前が分からない
        if (!seer.IsAlive() || !target.IsAlive() || !InDuel(target.PlayerId) || SameDuelGroup(seer.PlayerId, target.PlayerId)) return false;
        name = "<color=#7a7a7a>？？？</color>";
        return true;
    }
    private static string NameIn(PlayerControl pc)
    {
        var color = Palette.PlayerColors[pc.Data.DefaultOutfit.ColorId];
        return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{pc.Data.PlayerName}</color>";
    }
    /// <summary>同じ組か: 直接立ち合っている・同じ人と立ち合っている</summary>
    private static bool SameDuelGroup(byte a, byte b)
    {
        if (InDuelWith(a, b)) return true;
        foreach (var k in Duels.Keys)
        {
            var other = k.Item1 == a ? k.Item2 : k.Item2 == a ? k.Item1 : byte.MaxValue;
            if (other != byte.MaxValue && InDuelWith(other, b)) return true;
        }
        return false;
    }

    /******** 当てる (受け・弾き合いを待つ) ********/
    /// <summary>
    /// 斬りを当てる。サムライ同士・立ち合い中のキルボタンを持つ人には、少し待ってから当てる
    /// (その間に斬り返されたら弾き合い・キルボタンを押されたら口で受けられる)。倒した数を数えたら true
    /// </summary>
    private bool Strike(PlayerControl target, int damage, Vector2 dir)
    {
        if (DodgeUntil.TryGetValue(target.PlayerId, out var until) && Time.time < until)
        {
            Logger.Info($"{target.GetNameWithRole()} は飛び退いていて当たらなかった", nameof(Samurai));
            return false;
        }
        float wait = target.GetRoleClass() is Samurai ? ClashWindow
            : HasKillTimer(target) && InDuelWith(Player.PlayerId, target.PlayerId) ? ParryWindow : 0f;
        if (wait <= 0f) return ApplyStrike(target, damage, dir);
        var p = new PendingHit { By = this, Target = target.PlayerId, Damage = damage, Dir = dir };
        Pending.Add(p);
        _ = new LateTask(() =>
        {
            Pending.Remove(p);
            if (p.Cancelled || !GameStates.IsInTask || !Player.IsAlive() || target == null || !target.IsAlive()) return;
            if (DodgeUntil.TryGetValue(target.PlayerId, out var u) && Time.time < u) return;
            if (ApplyStrike(target, damage, dir)) UpdatePath();
        }, wait, "Samurai.PendingHit");
        return false;
    }
    private bool ApplyStrike(PlayerControl target, int damage, Vector2 dir)
    {
        var counted = Hit(target, damage);
        // のけぞり・吹っ飛び: 強い当たりは斬られた向きへ弾き飛ばす
        if (!counted && target.IsAlive() && damage >= 30)
            SnapBy(target, dir, damage >= 40 ? 1.4f : 0.9f);
        return counted;
    }

    /// <summary>pc を dir の向きへ最大 dist 動かす (壁の手前・体が壁に重ならない所まで)</summary>
    private static void SnapBy(PlayerControl pc, Vector2 dir, float dist)
    {
        if (pc == null || !pc.IsAlive() || pc.inVent || pc.inMovingPlat || pc.onLadder || dir.sqrMagnitude < 0.0001f) return;
        dir = dir.normalized;
        var go = Reach(pc.GetTruePosition(), dir, dist);
        if (go <= 0f) return;
        Warp(pc, (Vector2)pc.transform.position + dir * go);
    }

    /// <summary>
    /// 瞬間移動 (全員の画面)。RpcSnapTo だと、歩いているゲストの画面では動きの番号が追い越されて無視されることがあるので、
    /// ランダムスポーンと同じく番号を大きく進めて送る
    /// </summary>
    private static void Warp(PlayerControl pc, Vector2 position) => RandomSpawn.TP(pc.NetTransform, position);

    /******** 弾き合い・鍔迫り合い (サムライ同士) ********/
    /// <summary>自分に届きかけている別のサムライの斬りがあり、その相手へ斬り返したなら弾き合いにする</summary>
    private bool TryClash(Vector2 dir)
    {
        var me = Player.GetTruePosition();
        var p = Pending.FirstOrDefault(x => !x.Cancelled && x.Target == Player.PlayerId && x.By != this && x.By.Player != null && x.By.Player.IsAlive()
            && Vector2.Distance(me, x.By.Player.GetTruePosition()) <= SlashReach + 0.5f
            && Vector2.Angle(dir, x.By.Player.GetTruePosition() - me) <= 90f);
        if (p == null) return false;
        p.Cancelled = true;
        Pending.Remove(p);
        DoClash(p.By);
        return true;
    }
    private void DoClash(Samurai other)
    {
        var me = Player.GetTruePosition();
        var away = me - other.Player.GetTruePosition();
        UseKi(ClashCost);
        other.UseKi(ClashCost);
        SnapBy(Player, away, ClashPush);
        SnapBy(other.Player, -away, ClashPush);
        Player.RpcProtectedMurderPlayer(other.Player);
        other.Player.RpcProtectedMurderPlayer(Player);
        Logger.Info($"{Player.GetNameWithRole()} と {other.Player.GetNameWithRole()} の刀が弾き合った", nameof(Samurai));
        var key = Key(Player.PlayerId, other.Player.PlayerId);
        var now = Time.time;
        if (LastClash.TryGetValue(key, out var last) && now - last <= BindChain && bind == null) StartBind(this, other);
        LastClash[key] = now;
        Utils.NotifyRoles(SpecifySeer: Player);
        Utils.NotifyRoles(SpecifySeer: other.Player);
    }

    /// <summary>鍔迫り合い: 二人とも動けず、BindTime 秒の間のキルボタンの連打の多い方が勝つ</summary>
    private static void StartBind(Samurai a, Samurai b)
    {
        var restore = Freeze(new[] { a.Player, b.Player });
        bind = new BindState { A = a, B = b, Restore = restore };
        var me = bind;
        Logger.Info($"鍔迫り合い: {a.Player.GetNameWithRole()} と {b.Player.GetNameWithRole()}", nameof(Samurai));
        Utils.NotifyRoles(SpecifySeer: a.Player);
        Utils.NotifyRoles(SpecifySeer: b.Player);
        _ = new LateTask(() =>
        {
            if (bind != me) return;
            bind = null;
            me.Restore?.Invoke();
            if (!GameStates.IsInTask) return;
            Logger.Info($"鍔迫り合いの結果: {me.A.Player.GetNameWithRole()} {me.CountA} - {me.CountB} {me.B.Player.GetNameWithRole()}", nameof(Samurai));
            if (me.CountA != me.CountB)
            {
                var (win, lose) = me.CountA > me.CountB ? (me.A, me.B) : (me.B, me.A);
                if (win.Player.IsAlive() && lose.Player.IsAlive())
                {
                    // 負けた方は刀が下がり、一太刀を受ける
                    lose.ki = 0f;
                    lose.spentUntil = Time.time + SpentTime;
                    lose.Player.SetKillCooldown(SpentTime);
                    var dir = lose.Player.GetTruePosition() - win.Player.GetTruePosition();
                    if (win.ApplyStrike(lose.Player, BindLoserDamage, dir)) win.UpdatePath();
                }
            }
            Utils.NotifyRoles(SpecifySeer: me.A.Player);
            Utils.NotifyRoles(SpecifySeer: me.B.Player);
        }, BindTime, "Samurai.BindEnd");
    }
    /// <summary>鍔迫り合いの最中ならキルボタンを連打として数える (数えたら true)</summary>
    private bool TryBindPress()
    {
        if (bind == null || (bind.A != this && bind.B != this)) return false;
        if (bind.A == this) bind.CountA++;
        else bind.CountB++;
        Utils.NotifyRoles(SpecifySeer: bind.A.Player);
        Utils.NotifyRoles(SpecifySeer: bind.B.Player);
        return true;
    }
    private string BindText()
    {
        if (bind == null || (bind.A != this && bind.B != this)) return "";
        var (mine, theirs) = bind.A == this ? (bind.CountA, bind.CountB) : (bind.CountB, bind.CountA);
        return $"\n<color=#ffd84d>鍔迫り合い！キルを連打しろ！ {mine} - {theirs}</color>";
    }

    /// <summary>その場で止める (速さを最小に)。戻す処理を返す (何度呼んでも 1 回だけ戻す)</summary>
    private static System.Action Freeze(IEnumerable<PlayerControl> players)
    {
        var list = players.Where(p => p != null).ToList();
        var speeds = list.ToDictionary(p => p.PlayerId, p => Main.AllPlayerSpeed.TryGetValue(p.PlayerId, out var v) ? v : Main.RealOptionsData.GetFloat(AmongUs.GameOptions.FloatOptionNames.PlayerSpeedMod));
        foreach (var p in list)
        {
            Main.AllPlayerSpeed[p.PlayerId] = Main.MinSpeed;
            p.MarkDirtySettings();
        }
        var done = false;
        return () =>
        {
            if (done) return;
            done = true;
            foreach (var p in list)
            {
                if (p == null) continue;
                Main.AllPlayerSpeed[p.PlayerId] = speeds[p.PlayerId];
                p.MarkDirtySettings();
            }
        };
    }

    /******** 舌の一撃・口で受ける (キルボタンを持つ人) ********/
    /// <summary>
    /// 立ち合い中のキルボタンを持つ人のキル (CheckMurder から)。止めるなら true。
    /// ・サムライの斬りが届きかけていれば、口で受けて弾く
    /// ・サムライ以外へのキルは止める (立ち合いの間はキルボタンが舌になる)
    /// ・立ち合っているサムライへのキルは通す (サムライの OnCheckMurderAsTarget で舌の一撃になる)
    /// </summary>
    public static bool BlockKillInDuel(PlayerControl killer, PlayerControl target)
    {
        if (!AmongUsClient.Instance.AmHost || killer == null || target == null || killer.GetRoleClass() is Samurai) return false;
        var foes = Instances.Where(s => s.Player != null && s.Player.IsAlive() && InDuelWith(s.Player.PlayerId, killer.PlayerId)).ToList();
        // インポスターにした人は、戻すまでの間に立ち合いが終わっていても本当のキルはできない
        if (foes.Count == 0) return IsArmed(killer);
        var p = Pending.FirstOrDefault(x => !x.Cancelled && x.Target == killer.PlayerId && foes.Contains(x.By));
        if (p != null)
        {
            p.Cancelled = true;
            Pending.Remove(p);
            p.By.Parried(killer);
            return true;
        }
        // 立ち合いの間だけインポスターにした人のキル: 立ち合っているサムライなら打つ (本当のキルにはしない)
        if (IsArmed(killer))
        {
            if (target.GetRoleClass() is Samurai armedFoe && foes.Contains(armedFoe) && !armedFoe.ultRunning) armedFoe.TakeCounter(killer);
            SetFighterCooldown(killer);
            return true;
        }
        if (target.GetRoleClass() is Samurai s && foes.Contains(s)) return false;
        Logger.Info($"{killer.GetNameWithRole()} はサムライと立ち合い中なので、{target.GetNameWithRole()} をキルできない", nameof(Samurai));
        return true;
    }
    /// <summary>刀を口で受けられた: 当たらず、サムライは少し振れない</summary>
    private void Parried(PlayerControl by)
    {
        spentUntil = Mathf.Max(spentUntil, Time.time + ParryStun);
        Player.SetKillCooldown(ParryStun);
        Player.RpcProtectedMurderPlayer(by);
        TongueUsers.Add(by.PlayerId);
        SetFighterCooldown(by);
        Logger.Info($"{by.GetNameWithRole()} が {Player.GetNameWithRole()} の刀を口で受けた", nameof(Samurai));
        Utils.NotifyRoles(SpecifySeer: Player);
        Utils.NotifyRoles(SpecifySeer: by);
    }

    /******** 武装 (キルボタンを持たない人・Zero オリジナル) ********/
    /// <summary>立ち合いの間だけ、本人の画面でインポスターにしている人 → 元の本編の役職</summary>
    private static readonly Dictionary<byte, RoleTypes> ArmedFighters = new();

    /// <summary>立ち合いの間だけインポスターにしている人か (本人の画面でキルボタンがある)</summary>
    public static bool IsArmed(PlayerControl pc) => pc != null && ArmedFighters.ContainsKey(pc.PlayerId);

    /// <summary>
    /// インポスターにする人か: キルボタンを持たない人 (サムライ以外) 全員。
    /// ホストは本人の画面の役職を変えられない (キルボタンは MOD が出す) ので、ほかの人だけ
    /// </summary>
    private static bool ShouldArm(PlayerControl pc)
        => pc != null && pc.IsAlive() && !pc.AmOwner && pc.GetClientId() != -1 && !IsArmed(pc)
           && pc.GetRoleClass() is not Samurai && !HasKillTimer(pc);

    private static void Arm(PlayerControl pc)
    {
        var clientId = pc.GetClientId();
        ArmedFighters[pc.PlayerId] = pc.GetCustomRole().GetRoleTypes();
        // 本物のインポスター側の人は、この人の画面でクルーに見せる (仲間に見えないように)
        foreach (var other in Main.AllAlivePlayerControls)
        {
            if (other.PlayerId == pc.PlayerId || !GuardDog.IsRealImpostorSide(other)) continue;
            other.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
        }
        pc.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
        pc.MarkDirtySettings();
        Logger.Info($"{pc.GetNameWithRole()} : サムライとの立ち合いの間だけインポスターにした", nameof(Samurai));
    }

    private static void Disarm(byte id, string why)
    {
        if (!ArmedFighters.Remove(id, out var original)) return;
        var pc = Utils.GetPlayerById(id);
        if (pc == null || pc.Data == null || pc.Data.Disconnected) return;
        var clientId = pc.GetClientId();
        // 死んでいたら幽霊のクルー (生きた役職を送ると本人の画面で生き返る)。本物のインポスター側はクルーに見せたままでよい。
        // 立ち合いの間に自分でキルボタンを出した役職 (ルドルフの任命モードなど) は、インポスターのままにする
        var back = !pc.IsAlive() ? RoleTypes.CrewmateGhost : HasKillTimer(pc) ? RoleTypes.Impostor : original;
        if (clientId != -1) pc.RpcSetRoleDesync(back, clientId);
        pc.MarkDirtySettings();
        Logger.Info($"{pc.GetNameWithRole()} : 元の役職に戻した ({why})", nameof(Samurai));
        if (GameStates.IsInTask) Utils.NotifyRoles(SpecifySeer: pc);
    }
    private static void DisarmAll(string why)
    {
        foreach (var id in ArmedFighters.Keys.ToArray()) Disarm(id, why);
    }

    /// <summary>立ち合いの間のキルの待ち (舌の一撃)。インポスターにした人はキルできる役職ではないので、強制で送る</summary>
    private static void SetFighterCooldown(PlayerControl pc)
        => pc.SetKillCooldown(TongueCooldown, ForceProtect: IsArmed(pc));

    // 会議の前 (通報の時点) に元の役職に戻す (会議の画面で役職がずれないように)
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => DisarmAll("会議");

    /******** 回避 (ペット・キルボタンを持つ人) ********/
    private static float DodgeStockOf(byte id)
    {
        if (!DodgeStock.TryGetValue(id, out var s)) return DodgeMaxStock; // 立ち合いに入った時は満タン
        return Mathf.Min(DodgeMaxStock, s.stock + (Time.time - s.at) / DodgeRecharge);
    }
    /// <summary>サムライから離れる向きへ飛び退く。少しの間当たらない</summary>
    private static void Dodge(PlayerControl pc, Samurai foe)
    {
        var now = Time.time;
        if (DodgeLast.TryGetValue(pc.PlayerId, out var last) && now - last < DodgeGap) return;
        var stock = DodgeStockOf(pc.PlayerId);
        if (stock < 1f) return;
        DodgeStock[pc.PlayerId] = (stock - 1f, now);
        DodgeLast[pc.PlayerId] = now;
        DodgeUntil[pc.PlayerId] = now + DodgeInvuln;
        SnapBy(pc, pc.GetTruePosition() - foe.Player.GetTruePosition(), DodgeDistance);
        Logger.Info($"{pc.GetNameWithRole()} が飛び退いた (残り {stock - 1f:0.0})", nameof(Samurai));
        Utils.NotifyRoles(SpecifySeer: pc);
    }
    private static string DodgeText(byte id)
    {
        var n = Mathf.FloorToInt(DodgeStockOf(id));
        return new string('●', n) + new string('○', DodgeMaxStock - n);
    }

    /******** 光線を受ける ********/
    /// <summary>
    /// 波動砲のビームに当たった人がサムライなら、抜刀中で気があれば刀で受ける (WaveCannonBeam から)。受けたら true
    /// </summary>
    public static bool TryBlockBeam(PlayerControl target, Vector2 from)
    {
        if (!AmongUsClient.Instance.AmHost || target?.GetRoleClass() is not Samurai s) return false;
        if (!s.drawn || s.Spent || s.ki <= 0f || s.ultRunning) return false;
        s.UseKi(BeamCost);
        SnapBy(target, target.GetTruePosition() - from, BeamPush);
        target.RpcProtectedMurderPlayer(target);
        Logger.Info($"{target.GetNameWithRole()} が波動砲を刀で受けた", nameof(Samurai));
        Utils.NotifyRoles(SpecifySeer: target);
        return true;
    }

    /******** 刀の音 ********/
    /// <summary>
    /// 刀を振った音と光: 盾の演出をサムライの体に出す (サムライと近くの人の画面)。
    /// 盾の演出を受けるとキルの待ちが最初からになるので、キルボタンを持つ人 (サムライ本人は待ちが短いので出す) の画面には出さない
    /// </summary>
    private void SwingSound()
    {
        Player.RpcProtectedMurderPlayer(Player);
        var me = Player.GetTruePosition();
        foreach (var pc in Main.AllAlivePlayerControls)
        {
            if (pc == null || pc.PlayerId == Player.PlayerId || CustomNetObject.Is(pc) || pc.GetRoleClass() is Samurai || HasKillTimer(pc)) continue;
            if (Vector2.Distance(me, pc.GetTruePosition()) > SoundRange) continue;
            pc.RpcProtectedMurderPlayer(Player);
        }
    }
}
