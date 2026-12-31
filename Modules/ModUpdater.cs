using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static TownOfHostZero.Translator;

namespace TownOfHostZero
{
    [HarmonyPatch]
    public class ModUpdater
    {
        private static readonly string URL = "https://api.github.com/repos/botsu221211/TownOfHost_Zero";
        public static bool hasUpdate = false;
        public static bool isBroken = false;
        public static bool isChecked = false;
        // GitHub(botsu221211/TownOfHost_Zero)の最新リリースを確認する。リポジトリが無い/非公開の場合は確認に失敗するだけで動作に影響はない
        public static readonly bool EnableUpdateCheck = true;
        public static Version latestVersion = null;
        public static string latestTitle = null;
        public static string downloadUrl = null;
        public static GenericPopup InfoPopup;

        [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start)), HarmonyPostfix, HarmonyPriority(Priority.LowerThanNormal)]
        public static void StartPostfix()
        {
            DeleteOldDLL();
            InfoPopup = UnityEngine.Object.Instantiate(Twitch.TwitchManager.Instance.TwitchPopup);
            InfoPopup.name = "InfoPopup";
            InfoPopup.TextAreaTMP.GetComponent<RectTransform>().sizeDelta = new(2.5f, 2f);
            // GitHub への問い合わせだけ裏で行う(返事を待つ間にメインメニューが止まらないように)。中身を読むのはメインのスレッドで
            // 裏のスレッドでゲーム本体の関数やログを呼ぶと「Fatal error in GC: Collecting from unknown thread」で落ちるため
            if (!isChecked && EnableUpdateCheck && checkTask == null)
            {
                checkBeta = Main.BetaBuildURL.Value != "";
                var url = checkBeta ? Main.BetaBuildURL.Value : URL + "/releases/latest";
                checkTask = Task.Run(() => FetchRelease(url));
            }
            ApplyUpdateButtonWhenChecked();
        }
        private static Task<(string body, string error)> checkTask;
        private static bool checkBeta, checkParsed;
        /// <summary>確認が終わるのを待って(メインのスレッドで)中身を読み、アップデートのボタンを出す</summary>
        private static void ApplyUpdateButtonWhenChecked()
        {
            if (checkTask != null && !checkTask.IsCompleted)
            {
                _ = new LateTask(ApplyUpdateButtonWhenChecked, 0.5f, "ModUpdater.Wait");
                return;
            }
            if (checkTask != null && !checkParsed)
            {
                checkParsed = true;
                var (body, error) = checkTask.Result;
                if (error != null)
                {
                    isBroken = true;
                    Logger.Error($"リリースのチェックに失敗しました。\n{error}", "CheckRelease", false);
                }
                else ParseRelease(body, checkBeta);
            }
            if (Templates.SimpleButton.IsNullOrDestroyed(MainMenuManagerPatch.UpdateButton)) return;
            var button = MainMenuManagerPatch.UpdateButton.Button;
            button.gameObject.SetActive(hasUpdate);
            button.transform.Find("FontPlacer/Text_TMP")?.GetComponent<TMPro.TMP_Text>()?.SetText($"<size=7><color=#00bfff>TownOfHost</color>_<color=#3b82f6>Zero</color><color=#ffff00>\n★ UPDATE ★</color>\n[ <color=#73e673>{latestTitle}</color> ]</size>");
        }
        /// <summary>GitHub にリリースを問い合わせる (裏のスレッドで動く。ゲーム本体の関数・ログは呼ばない)</summary>
        private static async Task<(string body, string error)> FetchRelease(string url)
        {
            try
            {
                using HttpClient client = new();
                client.DefaultRequestHeaders.Add("User-Agent", "TownOfHost Updater");
                using var response = await client.GetAsync(new Uri(url), HttpCompletionOption.ResponseContentRead);
                if (!response.IsSuccessStatusCode || response.Content == null) return (null, $"ステータスコード: {response.StatusCode}");
                return (await response.Content.ReadAsStringAsync(), null);
            }
            catch (Exception ex) { return (null, ex.ToString()); }
        }
        /// <summary>リリースの中身を読む (メインのスレッドで)</summary>
        private static bool ParseRelease(string result, bool beta)
        {
            try
            {
                JObject data = JObject.Parse(result);
                if (beta)
                {
                    latestTitle = data["name"].ToString();
                    downloadUrl = data["url"].ToString();
                    hasUpdate = latestTitle != ThisAssembly.Git.Commit;
                }
                else
                {
                    latestVersion = new(data["tag_name"]?.ToString().TrimStart('v'));
                    latestTitle = $"v{latestVersion}";
                    JArray assets = data["assets"].Cast<JArray>();
                    for (int i = 0; i < assets.Count; i++)
                    {
                        if (assets[i]["name"].ToString() == "TownOfHost_Zero-Steam.dll" && Constants.GetPlatformType() == Platforms.StandaloneSteamPC)
                        {
                            downloadUrl = assets[i]["browser_download_url"].ToString();
                            break;
                        }
                        if (assets[i]["name"].ToString() == "TownOfHost_Zero-Epic.dll" && Constants.GetPlatformType() == Platforms.StandaloneEpicPC)
                        {
                            downloadUrl = assets[i]["browser_download_url"].ToString();
                            break;
                        }
                        if (assets[i]["name"].ToString() == $"TownOfHost_Zero-v{latestVersion}.dll")
                            downloadUrl = assets[i]["browser_download_url"].ToString();
                        // バージョンの付いていない名前(README で案内している TownOfHost_Zero.dll)でも更新できるようにする
                        else if (downloadUrl == null && assets[i]["name"].ToString() == "TownOfHost_Zero.dll")
                            downloadUrl = assets[i]["browser_download_url"].ToString();
                    }
                    hasUpdate = latestVersion.CompareTo(Main.version) > 0;
                }
                if (downloadUrl == null)
                {
                    Logger.Error("ダウンロードURLを取得できませんでした。", "CheckRelease");
                    return false;
                }
                isChecked = true;
                isBroken = false;
            }
            catch (Exception ex)
            {
                isBroken = true;
                Logger.Error($"リリースのチェックに失敗しました。\n{ex}", "CheckRelease", false);
                return false;
            }
            return true;
        }
        public static void StartUpdate(string url)
        {
            ShowPopup(GetString("updatePleaseWait"));
            if (!BackupDLL())
            {
                ShowPopup(GetString("updateManually"), true);
                return;
            }
            _ = DownloadDLL(url);
            return;
        }
        public static bool BackupDLL()
        {
            try
            {
                File.Move(Assembly.GetExecutingAssembly().Location, Assembly.GetExecutingAssembly().Location + ".bak");
            }
            catch
            {
                Logger.Error("バックアップに失敗しました", "BackupDLL");
                return false;
            }
            return true;
        }
        public static void DeleteOldDLL()
        {
            try
            {
                foreach (var path in Directory.EnumerateFiles(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "*.bak"))
                {
                    Logger.Info($"{Path.GetFileName(path)}を削除", "DeleteOldDLL");
                    File.Delete(path);
                }
            }
            catch
            {
                Logger.Error("削除に失敗しました", "DeleteOldDLL");
            }
            return;
        }
        public static async Task<bool> DownloadDLL(string url)
        {
            try
            {
                using HttpClient client = new();
                using var response = await client.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    using var content = response.Content;
                    using var stream = content.ReadAsStream();
                    using var file = new FileStream($"BepInEx/plugins/TownOfHost_Zero-v{latestVersion}.dll", FileMode.Create, FileAccess.Write);
                    stream.CopyTo(file);
                    ShowPopup(GetString("updateRestart"), true);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"ダウンロードに失敗しました。\n{ex}", "DownloadDLL", false);
            }
            ShowPopup(GetString("updateManually"), true);
            return false;
        }
        private static void DownloadCallBack(object sender, DownloadProgressChangedEventArgs e)
        {
            ShowPopup($"{GetString("updateInProgress")}\n{e.BytesReceived}/{e.TotalBytesToReceive}({e.ProgressPercentage}%)");
        }
        private static void ShowPopup(string message, bool showButton = false)
        {
            if (InfoPopup != null)
            {
                InfoPopup.Show(message);
                var button = InfoPopup.transform.FindChild("ExitGame");
                if (button != null)
                {
                    button.gameObject.SetActive(showButton);
                    button.GetComponentInChildren<TextTranslatorTMP>().TargetText = StringNames.QuitLabel;
                    button.GetComponent<PassiveButton>().OnClick = new();
                    button.GetComponent<PassiveButton>().OnClick.AddListener((Action)(() =>
                    {
                        Application.OpenURL("https://github.com/botsu221211/TownOfHost_Zero/releases/latest");
                        Application.Quit();
                    }));
                }
            }
        }
    }
}