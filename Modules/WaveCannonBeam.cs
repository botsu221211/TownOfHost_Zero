using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 波動砲のビーム (TOH_Zero)。波動砲・波動砲ジャッカル・マッドレーザーで共通
/// 波動砲は SuperNewRoles から移植。ホストだけの MOD で見せる方法は TownOfHost-Pko の実装を参考にした
/// ・発射するとチャージ(その場で動けない。頭の上に砲台)→ ビーム(向いている方向に、名前の文字で大きなビームを描く)
/// ・ビームの間、ビームの線の上にいる人は死ぬ(死因: 蒸発)
/// ・会議・死亡・はしごでキャンセル
/// ・チャージを始めると全員にキルフラッシュ。ほかの人の名前の下に「チャージ中... ○s」を出す(TownOfHost-Pko と同じ)
/// 画像は送れないので、名前を巨大な文字(砲台と━)に置き換えて見せている
/// </summary>
public sealed class WaveCannonBeam
{
    public enum State { Idle, Charging, Beam }

    private readonly PlayerControl owner;
    private readonly Func<float> chargeTime;
    private readonly Func<float> beamTime;
    /// <summary>この人を撃てるか(味方を撃たない設定など)</summary>
    private readonly Func<PlayerControl, bool> canHit;
    /// <summary>ビームが終わった時(当たったか)</summary>
    private readonly Action<bool> onFinished;
    private readonly string beamColor;
    /// <summary>ほかの人に出す名前(波動砲・レーザー)</summary>
    private readonly string warnName;
    /// <summary>最後に名前を送り直した時の残り秒数(1 秒ごとに送り直す)</summary>
    private int lastShownSeconds;

    public State Now { get; private set; } = State.Idle;
    public bool IsActive => Now != State.Idle;
    private float timer;
    private bool facingLeft;
    private bool hit;
    private float savedSpeed;
    /// <summary>向きを決めるための、最後に横へ動いた向き(ホストの画面の向き FlipX は、少しだけ動いた時に変わらないことがある)</summary>
    private bool lastMoveLeft;
    private bool hasLastMove;
    private Vector2 lastPos;
    private bool hasLastPos;
    /// <summary>1 フレームでこれ以上横に動いたら、その向きを向いたとみなす</summary>
    private const float TurnThreshold = 0.005f;
    /// <summary>1 フレームでこれ以上動いたらテレポート(ベント・はしごなど)なので向きには使わない</summary>
    private const float TeleportThreshold = 1.5f;

    /// <summary>ビームの太さ(この距離より線から離れていれば当たらない)</summary>
    private const float BeamWidth = 1.3f;

    private static readonly List<WaveCannonBeam> All = new();

    /******** 砲台のダミー (右向き・左向き。絵は描き直さない) ********/
    private CustomNetObject cannonRight, cannonLeft;
    private static readonly Vector2 CannonFar = new(60f, 60f);
    /// <summary>砲台のダミーの位置 = 体の位置から少し下 (砲身がビームの高さに来るように。豆の体は砲台の絵の後ろに隠れる)</summary>
    private const float CannonOffsetY = 0.36f - 0.2f;
    private bool CannonLive => (facingLeft ? cannonLeft : cannonRight)?.IsLive == true;
    private void EnsureCannon()
    {
        if (owner == null || !owner.IsAlive() || !GameStates.IsInTask) return;
        if (cannonRight != null && !cannonRight.IsGone && cannonLeft != null && !cannonLeft.IsGone) return;
        var color = Palette.PlayerColors[owner.Data.DefaultOutfit.ColorId];
        var colorId = (byte)owner.Data.DefaultOutfit.ColorId;
        if (cannonRight == null || cannonRight.IsGone) cannonRight = CustomNetObject.Create(WaveCannonArt.Cannon(color, false), CannonFar, colorId);
        if (cannonLeft == null || cannonLeft.IsGone) cannonLeft = CustomNetObject.Create(WaveCannonArt.Cannon(color, true), CannonFar, colorId);
    }
    private void ShowCannon()
    {
        var pos = owner.GetTruePosition() + new Vector2(0f, CannonOffsetY);
        (facingLeft ? cannonRight : cannonLeft)?.MoveTo(CannonFar);
        (facingLeft ? cannonLeft : cannonRight)?.MoveTo(pos);
    }
    private void HideCannon()
    {
        cannonRight?.MoveTo(CannonFar);
        cannonLeft?.MoveTo(CannonFar);
    }
    private void ReleaseCannon()
    {
        cannonRight?.Despawn();
        cannonLeft?.Despawn();
        cannonRight = cannonLeft = null;
    }
    /// <summary>チャージ中かビーム中の波動砲があるか(名前を全員分送り直す必要があるか)</summary>
    public static bool AnyActive => All.Any(b => b.IsActive) || Roles.Neutral.Knockouter.NamesActive;

    public WaveCannonBeam(PlayerControl owner, Func<float> chargeTime, Func<float> beamTime, Func<PlayerControl, bool> canHit, Action<bool> onFinished, string beamColor = "#00CFFF", string warnName = "波動砲")
    {
        this.warnName = warnName;
        // 全員の名前の下にチャージの残りを出す(同じ関数なので何回足しても 1 つ)
        CustomRoleManager.LowerOthers.Add(GetLowerTextForOthers);
        this.owner = owner;
        this.chargeTime = chargeTime;
        this.beamTime = beamTime;
        this.canHit = canHit;
        this.onFinished = onFinished;
        this.beamColor = beamColor;
        All.Add(this);
    }
    public void Dispose()
    {
        Cancel();
        ReleaseCannon();
        All.Remove(this);
    }
    [Attributes.GameModuleInitializer]
    public static void Init() => All.Clear();

    /// <summary>発射(チャージを始める)。もうチャージ中・ビーム中なら false</summary>
    public bool Start()
    {
        if (!AmongUsClient.Instance.AmHost || IsActive || owner == null || !owner.IsAlive()) return false;
        Now = State.Charging;
        timer = 0f;
        hit = false;
        // 向きはボタンを押した時に決める(チャージ中は動けないので変わらない)
        facingLeft = hasLastMove ? lastMoveLeft : owner.cosmetics.FlipX;
        // チャージ中は動けない
        savedSpeed = Main.AllPlayerSpeed[owner.PlayerId];
        Main.AllPlayerSpeed[owner.PlayerId] = Main.MinSpeed;
        owner.MarkDirtySettings();
        Logger.Info($"{owner.GetNameWithRole()} : 波動砲のチャージを始めた", nameof(WaveCannonBeam));
        lastShownSeconds = RemainingSeconds;
        ShowCannon();
        // 全員にキルフラッシュ(音)で知らせる
        foreach (var pc in Main.AllPlayerControls) pc.KillFlash();
        Utils.NotifyRoles(ForceLoop: true);
        return true;
    }

    /// <summary>キャンセル(会議・死亡・はしご)。動けるように戻す</summary>
    public void Cancel()
    {
        if (!IsActive) return;
        Now = State.Idle;
        RestoreSpeed();
        HideCannon();
        Logger.Info($"{owner?.GetNameWithRole()} : 波動砲をキャンセル", nameof(WaveCannonBeam));
        if (AmongUsClient.Instance.AmHost && !GameStates.IsMeeting) Utils.NotifyRoles(ForceLoop: true);
    }

    private void RestoreSpeed()
    {
        if (owner == null) return;
        Main.AllPlayerSpeed[owner.PlayerId] = savedSpeed > 0 ? savedSpeed : Main.NormalOptions.PlayerSpeedMod;
        owner.MarkDirtySettings();
    }

    /// <summary>持ち主の OnFixedUpdate から毎フレーム呼ぶ(ホスト)</summary>
    public void Update()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        TrackFacing();
        if (owner != null && !owner.IsAlive()) { if (cannonRight != null || cannonLeft != null) ReleaseCannon(); }
        else if (!IsActive) EnsureCannon();
        if (!IsActive) return;
        if (owner == null || !owner.IsAlive() || GameStates.IsMeeting || MeetingHud.Instance != null || !GameStates.IsInTask)
        {
            Cancel();
            return;
        }
        if (owner.onLadder || owner.inVent || owner.inMovingPlat)
        {
            Cancel();
            return;
        }
        timer += Time.fixedDeltaTime;
        if (Now == State.Charging)
        {
            if (timer >= chargeTime()) { Fire(); return; }
            // 残り秒数が変わったら名前を送り直す(カウントダウン)
            var seconds = RemainingSeconds;
            if (seconds != lastShownSeconds)
            {
                lastShownSeconds = seconds;
                Utils.NotifyRoles(ForceLoop: true);
            }
            return;
        }
        // ビーム中
        ApplyHit();
        if (timer >= beamTime()) Finish();
    }

    /// <summary>持ち主が最後に横へ動いた向きを覚えておく(本人の画面の向きに近い)</summary>
    private void TrackFacing()
    {
        if (owner == null || !owner.IsAlive() || IsActive) { hasLastPos = false; return; }
        var pos = owner.GetTruePosition();
        if (hasLastPos)
        {
            var d = pos - lastPos;
            if (d.magnitude < TeleportThreshold && Mathf.Abs(d.x) > TurnThreshold)
            {
                lastMoveLeft = d.x < 0f;
                hasLastMove = true;
            }
        }
        lastPos = pos;
        hasLastPos = true;
    }

    private void Fire()
    {
        Now = State.Beam;
        timer = 0f;
        Logger.Info($"{owner.GetNameWithRole()} : 波動砲を発射({(facingLeft ? "左" : "右")})", nameof(WaveCannonBeam));
        Utils.NotifyRoles(ForceLoop: true);
        ApplyHit();
    }

    private void Finish()
    {
        Now = State.Idle;
        RestoreSpeed();
        HideCannon();
        Utils.NotifyRoles(ForceLoop: true);
        Logger.Info($"{owner.GetNameWithRole()} : 波動砲が終わった(当たり: {hit})", nameof(WaveCannonBeam));
        onFinished?.Invoke(hit);
    }

    /// <summary>ビームの線の上にいる人を倒す</summary>
    private void ApplyHit()
    {
        var myPos = owner.GetTruePosition();
        var dir = facingLeft ? Vector2.left : Vector2.right;
        foreach (var target in Main.AllAlivePlayerControls.ToArray())
        {
            if (target == null || target.PlayerId == owner.PlayerId || !target.IsAlive()) continue;
            if (CustomNetObject.Is(target)) continue;
            var toTarget = target.GetTruePosition() - myPos;
            var along = Vector2.Dot(toTarget, dir);
            if (along <= 0) continue;
            if ((toTarget - dir * along).magnitude > BeamWidth) continue;
            if (!canHit(target)) continue;
            // 期間限定(クリスマス): ラバーズは爆破でしか死なない
            if (Christmas.LoversBombOnly && Christmas.IsProtectedLover(target)) continue;

            var state = PlayerState.GetByPlayerId(target.PlayerId);
            state.DeathReason = CustomDeathReason.Evaporation;
            target.SetRealKiller(owner);
            target.RpcMurderPlayer(target);
            hit = true;
            owner.KillFlash();
            Logger.Info($"{owner.GetNameWithRole()} の波動砲が {target.GetNameWithRole()} に当たった", nameof(WaveCannonBeam));
        }
    }

    /******** 名前(ビームの絵) ********/

    /// <summary>
    /// seer の画面での target の名前を、波動砲の絵に置き換えるか(Utils.NotifyRoles から呼ぶ)
    /// </summary>
    public static bool TryGetName(PlayerControl seer, PlayerControl target, bool isForMeeting, out string name)
    {
        name = null;
        if (isForMeeting || target == null) return false;
        if (Roles.Neutral.Knockouter.TryGetName(seer, target, out name)) return true;
        if (ZeusBolt.TryGetName(target, out name)) return true;
        if (RiftFx.TryGetName(target, out name)) return true;
        if (Roles.Neutral.NineTailedFox.TryGetBurnName(target, out name)) return true;
        var beam = All.FirstOrDefault(b => b.IsActive && b.owner != null && b.owner.PlayerId == target.PlayerId);
        if (beam == null) return false;
        name = beam.BuildName(seer);
        return name != null;
    }

    /// <summary>
    /// ホストの画面の名前(FixedUpdatePatch から毎フレーム呼ぶ)。
    /// ホストの画面の名前は毎フレーム組み立て直されるので、ここで絵に置き換えないと一瞬で消える
    /// </summary>
    public static bool TryGetHostName(PlayerControl seer, PlayerControl target, string suffix, out string name)
    {
        name = null;
        if (!AmongUsClient.Instance.AmHost || seer == null || target == null || !TryGetName(seer, target, false, out var picture)) return false;
        // ホスト自身が撃っている時は、ほかの人の画面の本人と同じ並び(役職名はホストの画面では別の文字なので空にする)
        name = seer.PlayerId == target.PlayerId ? WrapSelfName(picture, "", suffix ?? "") : picture;
        return true;
    }

    /// <summary>
    /// 本人の画面の名前: 名前の部分だけを絵にして、上の役職名の行と下の文字(チャージの残りなど)は残す。
    /// ビームの行の高さ(line-height)は、この並び(TownOfHost-Pko の自分の名前の組み立て方)に合わせて決められているので、
    /// 名前を丸ごと絵に置き換えると、本人の画面だけビームが上にずれる
    /// </summary>
    public static string WrapSelfName(string picture, string roleName, string lower)
    {
        string s = roleName + "\r\n" + picture;
        if (lower != "") s = "\n" + s + "<line-height=85%>\r\n " + lower + "</line-height>";
        return "<line-height=85%>" + s + "\r\n";
    }

    /// <summary>
    /// 撃っている本人の画面の、名前の下の文字。ビームの絵の高さは下の文字が 1 行だけの時に合わせてあるので、
    /// ほかの下の文字 (ペットのクールダウンなど) は出さず、TownOfHost-Pko と同じ大きさの 1 行にする (行が増えると本人の画面だけビームがずれる)。
    /// 撃っていない時は今までの文字のまま
    /// </summary>
    public static string SelfLower(PlayerControl seer, string normal)
    {
        var beam = All.FirstOrDefault(b => b.IsActive && b.owner != null && seer != null && b.owner.PlayerId == seer.PlayerId);
        if (beam == null) return normal;
        return beam.Now == State.Charging
            ? $"<size=100%><color=#ff0000>チャージ中... {beam.RemainingSeconds}s</color></size>"
            : "<size=60%><color=#00CFFF>発射中！</color></size>";
    }

    /// <summary>砲台の幅 (全角 1 文字 = 100 として、文字の大きさの合計)</summary>
    private const int CannonWidth = 1400;
    /// <summary>
    /// 砲台の絵 (SuperNewRoles の波動砲に寄せる)。体の色の車体 (後ろが斜め) に、黒い砲身。向いている方 (ビームの出る方) に砲身が来る
    /// </summary>
    private static string Cannon(string bodyColor, bool left)
    {
        var back = $"<size=500%><color={bodyColor}>{(left ? "◣" : "◢")}</color></size>";
        var hull = $"<size=500%><color={bodyColor}>■</color></size>";
        var barrel = $"<size=400%><color={(bodyColor == "#00000000" ? bodyColor : "#1a1a1a")}>━</color></size>";
        return left ? barrel + hull + back : back + hull + barrel;
    }

    private string BuildName(PlayerControl seer)
    {
        var myColor = "#" + ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[owner.Data.DefaultOutfit.ColorId]);
        var cannonShown = CannonLive;
        // 砲台のダミーが出ていれば、チャージ中は名前はそのまま (砲台はダミーで見せる)
        if (Now == State.Charging && cannonShown) return null;
        if (Now == State.Charging)
        {
            // チャージ中: 頭の上に砲台(向いている方向に寄せる)
            bool fl = facingLeft;
            string bigStar = Cannon(myColor, fl);
            string blank = "　　　";
            return "<line-height=1200%>\n" + (fl ? bigStar + blank : blank + bigStar) + "</line-height>";
        }
        // ビーム中: 砲台から向いている方向に、巨大な━を伸ばす
        bool wider = seer.PlayerId != owner.PlayerId;
        // 砲台のダミーが出ていれば、名前の砲台は透明にして場所だけ取り、出口に爆発を描く
        string star = cannonShown
            ? $"<voffset=0.35em>{Cannon("#00000000", facingLeft)}</voffset>"
            : $"<voffset=0.35em>{Cannon(myColor, facingLeft)}</voffset>";
        string burst = cannonShown ? WaveCannonArt.Burst() : "";
        string beamText = $"<color={beamColor}>━━━━━━━</color>";
        // 砲台は★ (800%) より CannonWidth - 800 だけ広いので、そのぶん間をつめて、ビームの出る位置を変えない
        string space = $"<size={1200 - (CannonWidth - 800)}%>　</size>";
        string sB = facingLeft ? star + space : space + star;
        string lB = facingLeft ? beamText + beamText + burst + sB : sB + burst + beamText + beamText;
        string hugeBlank = "<alpha=#00>　　　　　　　　　　</alpha>";
        string ls = wider ? "<line-height=5300%>\n" : "<line-height=4300%>\n";
        string ss = "<size=5000%>", se = "</size></line-height>";
        return facingLeft
            ? ls + $"{ss}{lB}{se}{ss}{hugeBlank}{se}"
            : ls + $"{ss}{hugeBlank}{se}{ss}{lB}{se}";
    }

    /// <summary>チャージの残り秒数(切り上げ)</summary>
    private int RemainingSeconds => Mathf.CeilToInt(Math.Max(0f, chargeTime() - timer));

    /// <summary>名前の下に出す文字(本人: チャージの残り)</summary>
    public string GetLowerText(string idleText)
    {
        if (Now == State.Charging) return $"<color=#ff0000>チャージ中... {RemainingSeconds}s</color>";
        if (Now == State.Beam) return "<color=#00CFFF>発射中！</color>";
        return idleText ?? "";
    }

    /// <summary>ほかの人の名前の下に出す文字(誰かの波動砲がチャージ中なら残り秒数)。撃つ人はわからない</summary>
    private static string GetLowerTextForOthers(PlayerControl seer, PlayerControl seen, bool isForMeeting, bool isForHud)
    {
        seen ??= seer;
        if (seer == null || seen != seer || isForMeeting) return "";
        foreach (var beam in All)
        {
            if (beam.Now != State.Charging || beam.owner == null || !beam.owner.IsAlive()) continue;
            if (beam.owner.PlayerId == seer.PlayerId) continue;
            return $"<color=#ff0000>{beam.warnName}チャージ中... {beam.RemainingSeconds}s</color>";
        }
        return "";
    }
}
