using System;
using System.Linq;
using System.Text;
using HarmonyLib;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles.AddOns.Common;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Impostor;
using UnityEngine;

namespace TownOfHostZero
{
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
    class FixedUpdatePatch
    {
        private static StringBuilder Mark = new(20);
        private static StringBuilder Suffix = new(120);       
        private static float OptionsSendTimer = 1f;
        private static float SuffixTimer = 0f;
        /// <summary>名前の上の役職表示(RoleText)。毎回名前で探すと重いので、プレイヤーごとに覚えておく</summary>
        private static readonly System.Collections.Generic.Dictionary<IntPtr, TMPro.TextMeshPro> roleTextCache = new();
        /// <summary>名前の表示を作り直す間隔(FixedUpdate の回数)。毎回だと全員分の文字列を 1 秒に 50 回作ることになる</summary>
        private const int NameUpdateInterval = 3;
        private static TMPro.TextMeshPro GetRoleText(TMPro.TextMeshPro nameText)
        {
            if (roleTextCache.TryGetValue(nameText.Pointer, out var cached) && cached != null) return cached;
            var t = nameText.transform.Find("RoleText");
            var roleText = t != null ? t.GetComponent<TMPro.TextMeshPro>() : null;
            if (roleText != null)
            {
                if (roleTextCache.Count > 64) roleTextCache.Clear(); // 消えたプレイヤーの分がたまらないように
                roleTextCache[nameText.Pointer] = roleText;
            }
            return roleText;
        }
        private static void PeriodicSendDirtyGameOptions()
        {
            OptionsSendTimer -= Time.fixedDeltaTime;
            if (OptionsSendTimer > 0f) return;
            OptionsSendTimer = 0.2f; 
            try
            {
                GameOptionsSender.SendAllGameOptions();
            }
            catch (Exception ex)
            {
                Logger.Error($"PeriodicSendDirtyGameOptions で例外: {ex.Message}", "FixedUpdatePatch");
            }
        }
        public static void Postfix(PlayerControl __instance)
        {
            try
            {
                if (__instance == null) return; // 安全ガード
                // ダミー(CustomNetObject)にも本編は FixedUpdate を呼ぶので、プレイヤーとして扱わない
                if (CustomNetObject.Is(__instance)) return;

                var player = __instance;

                if (!AmongUsClient.Instance.AmHost) return;

                TargetArrow.OnFixedUpdate(player);
                TargetDeadArrow.OnFixedUpdate(player);
                VentSelect.OnFixedUpdate(player);
                CustomRoleManager.OnFixedUpdate(player);

                if (AmongUsClient.Instance.AmHost)
                {
                    // 実行クライアントがホストの場合のみ実行
                    if (GameStates.IsLobby && (!Main.AllowPublicRoom || ModUpdater.hasUpdate || !VersionChecker.IsSupported || !Main.IsPublicAvailableOnThisVersion) && AmongUsClient.Instance.IsGamePublic)
                        AmongUsClient.Instance.ChangeGamePublic(false);

                    if (GameStates.IsInTask && !ReportDeadBodyPatch.CannotReportList.Contains(__instance.PlayerId) && ReportDeadBodyPatch.WaitReport[__instance.PlayerId].Count > 0)
                    {
                        var info = ReportDeadBodyPatch.WaitReport[__instance.PlayerId][0];
                        ReportDeadBodyPatch.WaitReport[__instance.PlayerId].Clear();
                        Logger.Info($"{__instance.GetNameWithRole()}:通報可能になったため通報処理を行います", "ReportDeadbody");
                        __instance.ReportDeadBody(info);
                    }

                    DoubleTrigger.OnFixedUpdate(player);

                    // ターゲットのリセット
                    if (GameStates.IsInTask && player.IsAlive() && Options.LadderDeath.GetBool())
                    {
                        FallFromLadder.FixedUpdate(player);
                    }

                    if (GameStates.IsInGame && player.AmOwner)
                        DisableDevice.FixedUpdate();
                    if (player.AmOwner) Modules.Christmas.CheckTouchBomb();

                    if (__instance.AmOwner)
                    {
                        // 自分の名前の接尾辞は毎回作らなくてよい
                        SuffixTimer -= Time.fixedDeltaTime;
                        if (SuffixTimer <= 0f)
                        {
                            SuffixTimer = 0.5f;
                            Utils.ApplySuffix();
                        }
                        PeriodicSendDirtyGameOptions();
                    }
                }

                // LocalPlayer専用
                if (__instance.AmOwner)
                {
                    // キルターゲットの上書き処理
                    if (GameStates.IsInTask && !((__instance.Is(CustomRoleTypes.Impostor) && !__instance.Is(CustomRoles.Frenzy) && !__instance.Is(CustomRoles.Thanatophobia)) || __instance.Is(CustomRoles.Egoist)) && __instance.CanUseKillButton() && !__instance.Data.IsDead)
                    {
                        var players = __instance.GetPlayersInAbilityRangeSorted(false);
                        PlayerControl closest = players.Count <= 0 ? null : players[0];
                        var hud = HudManager.Instance;
                        if (hud != null && hud.KillButton != null)
                        {
                            hud.KillButton.SetTarget(closest);
                        }
                    }
                }

                // 役職テキストの表示
                // 名前の表示は数回に 1 回だけ作り直す(プレイヤーごとにずらして、同じ回に全員分を作らない)
                var tick = Mathf.RoundToInt(Time.fixedTime / Mathf.Max(Time.fixedDeltaTime, 0.001f));
                if ((tick + __instance.PlayerId) % NameUpdateInterval != 0) return;

                // safety: cosmetics/nameText may be null in some states; check before use
                var nameTextObj = __instance?.cosmetics?.nameText;
                if (nameTextObj == null) return;

                TMPro.TextMeshPro RoleText = null;
                try
                {
                    RoleText = GetRoleText(nameTextObj);
                }
                catch (Exception ex)
                {
                    Logger.Warn($"RoleText GetComponent で例外: {ex.Message}", "FixedUpdatePatch");
                    RoleText = null;
                }

                if (RoleText == null)
                {
                    // RoleText が null の場合は以降の表示処理を行わない
                    return;
                }

                // GameStates が null などの可能性を考慮して以降を保護
                if (GameStates.IsLobby)
                {
                    if (Main.playerVersion.TryGetValue(__instance.PlayerId, out var ver))
                    {
                        try
                        {
                            // MODを入れている人の名前は色を変える
                            // ・同じ TOH_Zero の同じバージョン: 水色
                            // ・別のMOD(フォーク): オレンジで上に MOD の名前
                            // ・バージョン違い: 赤で上にバージョン
                            var playerName = Modules.ReadyCheck.Decorate(__instance.PlayerId, Modules.LobbyTag.Decorate(__instance.PlayerId, __instance?.Data?.PlayerName));
                            if (Main.ForkId != ver.forkId) // フォークIDが違う場合
                                __instance.cosmetics.nameText.text = $"<color=#f07d0d><size=1.2>{ver.forkId}</size>\n{playerName}</color>";
                            else if (Main.version.CompareTo(ver.version) != 0)
                                __instance.cosmetics.nameText.text = $"<color=#ff0000><size=1.2>v{ver.version}</size>\n{playerName}</color>";
                            else
                                __instance.cosmetics.nameText.text = $"<color=#a1b0ff>{playerName}</color>";
                        }
                        catch (Exception ex)
                        {
                            Logger.Warn($"Lobby nameText 書き換えで例外: {ex.Message}", "FixedUpdatePatch");
                        }
                    }
                    else
                    {
                        try { __instance.cosmetics.nameText.text = Modules.ReadyCheck.Decorate(__instance.PlayerId, Modules.LobbyTag.Decorate(__instance.PlayerId, __instance?.Data?.PlayerName)); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                    }
                }

                if (GameStates.IsInGame)
                {
                    // まず seer (表示する側) を取得。LocalPlayer が null かもしれないので代替を用意
                    var seer = PlayerControl.LocalPlayer ?? __instance;
                    // seer が null であればロール表示を諦める
                    if (seer == null)
                    {
                        RoleText.enabled = false;
                        RoleText.text = "";
                        return;
                    }

                    // Utils.GetRoleNameAndProgressTextData は内部で ShipStatus 等を参照するので例外を吸収して安全に扱う
                    bool enabled = false;
                    string roleTextStr = "";
                    try
                    {
                        (enabled, roleTextStr) = Utils.GetRoleNameAndProgressTextData(false, seer, __instance);
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"GetRoleNameAndProgressTextData で例外: {ex.Message}", "FixedUpdatePatch");
                        enabled = false;
                        roleTextStr = "";
                    }

                    RoleText.enabled = enabled;
                    RoleText.text = roleTextStr;

                    if (!AmongUsClient.Instance.IsGameStarted && AmongUsClient.Instance.NetworkMode != NetworkModes.FreePlay)
                    {
                        RoleText.enabled = false; // ゲームが始まっておらずフリープレイでなければロールを非表示
                        if (!__instance.AmOwner)
                        {
                            try { __instance.cosmetics.nameText.text = __instance?.Data?.PlayerName; } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                        }
                    }

                    // 以下は name display の組み立て（多くの参照に nullガードを入れる）
                    var target = __instance;
                    string RealName = target.GetRealName();
                    Mark.Clear();
                    Suffix.Clear();

                    // 名前色等の処理（seer・target の null をチェックしつつ）
                    try
                    {
                        if (target.AmOwner && AmongUsClient.Instance.IsGameStarted)
                        {
                            if (target.Is(CustomRoles.Sending))
                            {
                                string str = Sending.RealNameChange();
                                if (!string.IsNullOrEmpty(str))
                                {
                                    RealName = str;
                                }
                            }
                            else if (Options.IsCCMode)
                            {
                                RealName = Utils.ColorString(seer.GetRoleColor(), seer.GetRoleInfo());
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"名前変更処理で例外: {ex.Message}", "FixedUpdatePatch");
                    }

                    // NameColorManager 準拠の処理（安全第一でラップ）
                    try
                    {
                        RealName = RealName.ApplyNameColorData(seer, target, false);
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"ApplyNameColorData で例外: {ex.Message}", "FixedUpdatePatch");
                    }

                    // trueRoleName の color 上書き（null 安全に）
                    try
                    {
                        (Color c, string t) = (Color.clear, "");
                        var targetRoleClass = target.GetRoleClass();
                        targetRoleClass?.OverrideShowMainRoleText(ref c, ref t);
                        // 覚醒前の覚醒役職の色の上書き(クルーメイト(?)の色)は本人の名前だけ。
                        // ほかの人の名前に付けると、ホストの画面でだけ誰が覚醒役職か分かってしまう
                        if (target != seer && TownOfHostZero.Roles.Core.Interfaces.AwakeningRole.IsUnaware(target)) c = Color.clear;
                        // ステファインダーの赤(キル後)も本人の名前だけ
                        if (target != seer && target.Is(CustomRoles.Stefinder)) c = Color.clear;
                        if (c != Color.clear)
                        {
                            RealName = RealName.Color(c); // 既存の Color 拡張を利用
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"OverrideShowMainRoleText で例外: {ex.Message}", "FixedUpdatePatch");
                    }

                    // Mark / Suffix の組み立て（null 安全に）
                    try
                    {
                        var seerRole = seer.GetRoleClass();
                        Mark.Append(seerRole?.GetMark(seer, target, false));
                        Mark.Append(CustomRoleManager.GetMarkOthers(seer, target, false));
                        Mark.Append(Lovers.GetMark(seer, target));

                        if (seer == target && ReportDeadBodyPatch.DontReportMarkList.Contains(seer.PlayerId))
                            Mark.Append(Utils.ColorString(Palette.Orange, "◀×"));

                        Suffix.Append(CustomRoleManager.GetLowerTextOthers(seer, target));
                        Suffix.Append(seerRole?.GetSuffix(seer, target));
                        Suffix.Append(CustomRoleManager.GetSuffixOthers(seer, target));
                        if (seer.Is(CustomRoles.Management))
                        {
                            Suffix.Append(Management.GetSuffix(seer, target));
                        }
                        Suffix.Append(TargetDeadArrow.GetDeadBodiesArrow(seer, target));
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"Mark/Suffix 組み立てで例外: {ex.Message}", "FixedUpdatePatch");
                    }

                    try
                    {
                        if (Utils.IsActive(SystemTypes.Comms) && Options.CommsCamouflage.GetBool() && !Options.IsSyncColorMode)
                            RealName = $"<size=0>{RealName}</size> ";
                    }
                    catch (Exception ex)
                    {
                        // Utils.IsActive で例外が出るケースがあるので吸収して続行
                        Logger.Warn($"IsActive チェックで例外: {ex.Message}", "FixedUpdatePatch");
                    }


                    string DeathReason = "";
                    try
                    {
                        if (seer?.Data != null && seer.Data.IsDead && seer.KnowDeathReason(target))
                            DeathReason = Utils.DeathReasonText(target.PlayerId, seer);
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"DeathReason 取得で例外: {ex.Message}", "FixedUpdatePatch");
                    }

                    // 画面反映
                    try
                    {
                        target.cosmetics.nameText.text = $"{RealName}{DeathReason}{Mark}";

                        if (Suffix.Length != 0)
                        {
                            RoleText.transform.SetLocalY(0.45f);
                            target.cosmetics.nameText.text += "\r\n" + Suffix.ToString();
                        }
                        else
                        {
                            RoleText.transform.SetLocalY(0.3f);
                        }
                        // 波動砲のチャージ・ビーム中は、ホストの画面でも名前を絵にする(TOH_Zero)
                        if (Modules.WaveCannonBeam.TryGetHostName(seer, target, Suffix.ToString(), out var waveHostName)) target.cosmetics.nameText.text = waveHostName;
                        target.cosmetics.nameText.text = Modules.NameArt.Decorate(seer, target, target.cosmetics.nameText.text, false); // 名前の上の絵 (執行官の銃など・TOH_Zero)
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"名前表示反映で例外: {ex.Message}", "FixedUpdatePatch");
                    }
                }
                else
                {
                    // ゲーム中でない場合は RoleText 座標を初期に戻す
                    try { RoleText.transform.SetLocalY(0.3f); } catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
                }
            }
            catch (Exception ex)
            {
                // Postfix 全体での保険: ここで例外が出てもゲームループを止めない
                Logger.Error($"FixedUpdatePatch.Postfix で例外: {ex.Message}", "FixedUpdatePatch");
                Logger.Exception(ex, "FixedUpdatePatch");
            }
        }
    }
}
