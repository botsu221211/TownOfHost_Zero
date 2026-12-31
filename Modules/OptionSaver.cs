using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TownOfHostZero.Modules;

public static class OptionSaver
{
    private static readonly DirectoryInfo SaveDataDirectoryInfo = new("./TOHZ_DATA/SaveData/");
    private static readonly DirectoryInfo PresetsDirectoryInfo = new($"{SaveDataDirectoryInfo.FullName}/Presets/");
    private static readonly FileInfo OptionSaverFileInfo = new($"{SaveDataDirectoryInfo.FullName}/Options_TOHZ.json");
    private static readonly LogHandler logger = Logger.Handler(nameof(OptionSaver));

    public static void Initialize()
    {
        if (!SaveDataDirectoryInfo.Exists)
        {
            SaveDataDirectoryInfo.Create();
            SaveDataDirectoryInfo.Attributes |= FileAttributes.Hidden;
        }
        if (!PresetsDirectoryInfo.Exists)
        {
            PresetsDirectoryInfo.Create();
        }
        if (!OptionSaverFileInfo.Exists)
        {
            OptionSaverFileInfo.Create().Dispose();
        }

        // Ensure preset files exist (create defaults if missing)
        for (int i = 0; i < OptionItem.NumPresets; i++)
        {
            var path = GetPresetFilePath(i);
            if (!File.Exists(path))
            {
                try
                {
                    File.WriteAllText(path, JsonSerializer.Serialize(new SerializablePresetData { Version = Version, PresetOptions = new Dictionary<int, int>() }, new JsonSerializerOptions { WriteIndented = true }));
                }
                catch (Exception ex)
                {
                    logger.Warn($"Preset file の作成に失敗しました: {ex.Message}");
                }
            }
        }
    }

    /// <summary>シングルオプションのみを生成</summary>
    private static SerializableSingleOptionsData GenerateSingleOptionsData()
    {
        Dictionary<int, int> singleOptions = new();
        foreach (var option in OptionItem.AllOptions)
        {
            if (option.IsSingleValue)
            {
                if (!singleOptions.TryAdd(option.Id, option.SingleValue))
                {
                    logger.Warn($"SingleOptionのID {option.Id} が重複");
                }
            }
        }
        return new SerializableSingleOptionsData
        {
            Version = Version,
            SingleOptions = singleOptions,
        };
    }

    /// <summary>指定プリセットのオプションデータを生成</summary>
    private static SerializablePresetData GeneratePresetData(int presetIndex)
    {
        Dictionary<int, int> presetOptions = new();
        foreach (var option in OptionItem.AllOptions)
        {
            if (!option.IsSingleValue && option.AllValues.Length > presetIndex)
            {
                if (!presetOptions.TryAdd(option.Id, option.AllValues[presetIndex]))
                {
                    logger.Warn($"プリセットオプションのID {option.Id} が重複");
                }
            }
        }
        return new SerializablePresetData
        {
            Version = Version,
            PresetOptions = presetOptions,
        };
    }

    /// <summary>シングルオプションデータを読み込み</summary>
    private static void LoadSingleOptionsData(SerializableSingleOptionsData serializableData)
    {
        if (serializableData?.Version != Version)
        {
            logger.Info($"読み込まれたシングルオプションのバージョンが一致しないためデフォルト値で上書きします");
            SaveSingleOptions();
            return;
        }

        Dictionary<int, int> singleOptions = serializableData.SingleOptions ?? new();
        foreach (var singleOption in singleOptions)
        {
            var id = singleOption.Key;
            var value = singleOption.Value;
            if (OptionItem.FastOptions.TryGetValue(id, out var optionItem))
            {
                optionItem.SetValue(value, doSave: false);
            }
        }
    }

    /// <summary>指定プリセットのデータを読み込み</summary>
    private static void LoadPresetData(int presetIndex, SerializablePresetData serializableData)
    {
        if (serializableData?.Version != Version)
        {
            logger.Info($"Preset {presetIndex} のバージョンが一致しないためスキップします");
            return;
        }

        Dictionary<int, int> presetOptions = serializableData.PresetOptions ?? new();
        foreach (var presetOption in presetOptions)
        {
            var id = presetOption.Key;
            var value = presetOption.Value;
            if (OptionItem.FastOptions.TryGetValue(id, out var optionItem))
            {
                // 配列要素を直接設定
                if (optionItem.AllValues.Length > presetIndex)
                    optionItem.AllValues[presetIndex] = value;
            }
        }
    }

    /// <summary>シングルオプションをjsonファイルに保存</summary>
    private static void SaveSingleOptions()
    {
        // 接続済みで，ホストじゃなければ保存しない
        if (AmongUsClient.Instance != null && !AmongUsClient.Instance.AmHost)
        {
            return;
        }

        try
        {
            var jsonString = JsonSerializer.Serialize(GenerateSingleOptionsData(), new JsonSerializerOptions { WriteIndented = true });
            SafeFile.WriteAllText(OptionSaverFileInfo.FullName, jsonString); // Zero: 途中で落ちても壊れないように
        }
        catch (Exception ex)
        {
            logger.Warn($"シングルオプションの保存に失敗しました: {ex.Message}");
        }
    }

    /// <summary>指定プリセットをjsonファイルに保存</summary>
    private static void SavePreset(int presetIndex)
    {
        // 接続済みで，ホストじゃなければ保存しない
        if (AmongUsClient.Instance != null && !AmongUsClient.Instance.AmHost)
        {
            return;
        }

        try
        {
            var presetFilePath = GetPresetFilePath(presetIndex);
            var jsonString = JsonSerializer.Serialize(GeneratePresetData(presetIndex), new JsonSerializerOptions { WriteIndented = true });
            SafeFile.WriteAllText(presetFilePath, jsonString); // Zero: 途中で落ちても壊れないように
        }
        catch (Exception ex)
        {
            logger.Warn($"Preset {presetIndex} の保存に失敗しました: {ex.Message}");
        }
    }

    /// <summary>全プリセットをjsonファイルに保存</summary>
    private static void SaveAllPresets()
    {
        for (int i = 0; i < OptionItem.NumPresets; i++)
        {
            SavePreset(i);
        }
    }

    /// <summary>現在のオプションをjsonファイルに保存</summary>
    public static void Save()
    {
        // Zero: 保存したファイルを読み込む前に保存すると、初期値でファイルを上書きしてしまう(起動のたびに設定が消える原因)
        if (!loaded)
        {
            if (!warnedEarlySave)
            {
                warnedEarlySave = true;
                logger.Warn($"設定の読み込み前に保存しようとしたので止めました\n{Environment.StackTrace}");
            }
            return;
        }
        SaveSingleOptions();
        SaveAllPresets();
        // Zero: 保存した件数をログに出す (設定が消えた時に、いつ何を保存したか追えるように)
        if (AmongUsClient.Instance == null || AmongUsClient.Instance.AmHost)
            logger.Info($"設定を保存 (プリセット {OptionItem.CurrentPreset + 1}・全 {OptionItem.AllOptions.Count} 件)");
        else
            logger.Info("ホストではないので設定を保存しませんでした");
    }

    /// <summary>シングルオプションをjsonファイルから読み込み</summary>
    private static void LoadSingleOptions()
    {
        if (!OptionSaverFileInfo.Exists)
        {
            logger.Info("シングルオプションデータが存在しないためデフォルト値を保存");
            SaveSingleOptions();
            return;
        }

        // Zero: 本体が壊れていたら控え(.bak)から読む。どちらも読めない時だけ初期値で上書きする
        if (SafeFile.TryRead(OptionSaverFileInfo.FullName, json => JsonSerializer.Deserialize<SerializableSingleOptionsData>(json), out var data, out _))
        {
            LoadSingleOptionsData(data);
            logger.Info($"シングルオプションを読み込み ({data.SingleOptions?.Count ?? 0} 件)");
        }
        else
        {
            logger.Warn("シングルオプションを読み込めませんでした。デフォルト値で上書きします");
            SaveSingleOptions();
        }
    }

    /// <summary>指定プリセットをjsonファイルから読み込み</summary>
    private static void LoadPreset(int presetIndex)
    {
        var presetFilePath = GetPresetFilePath(presetIndex);
        if (!File.Exists(presetFilePath))
        {
            logger.Info($"Preset {presetIndex} が存在しないため作成します");
            SavePreset(presetIndex);
            return;
        }

        // Zero: 本体が壊れていたら控え(.bak)から読む。どちらも読めない時だけ初期値で上書きする
        if (SafeFile.TryRead(presetFilePath, json => JsonSerializer.Deserialize<SerializablePresetData>(json), out var data, out _))
        {
            LoadPresetData(presetIndex, data);
            logger.Info($"Preset {presetIndex} を読み込み ({data.PresetOptions?.Count ?? 0} 件)");
        }
        else
        {
            logger.Warn($"Preset {presetIndex} を読み込めませんでした。デフォルト値で上書きします");
            SavePreset(presetIndex);
        }
    }

    /// <summary>全プリセットをjsonファイルから読み込み</summary>
    private static void LoadAllPresets()
    {
        for (int i = 0; i < OptionItem.NumPresets; i++)
        {
            LoadPreset(i);
        }
    }

    /// <summary>すべてのオプションをjsonファイルから読み込み</summary>
    public static void Load()
    {
        LoadSingleOptions();
        LoadAllPresets();
        loaded = true;
    }
    private static bool loaded;
    private static bool warnedEarlySave;

    /// <summary>プリセットファイルパスを取得</summary>
    private static string GetPresetFilePath(int presetIndex)
    {
        return Path.Combine(PresetsDirectoryInfo.FullName, $"Preset_{presetIndex}.json");
    }

    /// <summary>シングルオプションのみjsonに適した形式</summary>
    public class SerializableSingleOptionsData
    {
        public int Version { get; init; }
        public Dictionary<int, int> SingleOptions { get; init; }
    }

    /// <summary>プリセットオプションのみjsonに適した形式</summary>
    public class SerializablePresetData
    {
        public int Version { get; init; }
        public Dictionary<int, int> PresetOptions { get; init; }
    }

    /// <summary>オプションの形式に互換性のない変更(プリセット数変更など)を加えるときはここの数字を上げる</summary>
    public static readonly int Version = 0;
}
