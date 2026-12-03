using System;
using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScreenPin.Models;

namespace ScreenPin.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions
        _jsonOptions = new()
        {
            WriteIndented = true,

            PropertyNameCaseInsensitive = true,

            Converters =
            {
                new JsonStringEnumConverter()
            }
        };

    public static SettingsService Instance { get; }
        = new SettingsService();

    public string SettingsDirectory { get; }

    public string SettingsFilePath { get; }

    public AppSettings Current { get; private set; }
        = new AppSettings();

    public event Action<AppSettings>? SettingsChanged;

    private bool _settingsFileUnreadable;

    private SettingsService()
    {
        SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "ScreenPin");

        SettingsFilePath = Path.Combine(
            SettingsDirectory,
            "settings.json");
    }

    public void Load()
    {
        try
        {
            Directory.CreateDirectory(
                SettingsDirectory);

            if (!File.Exists(SettingsFilePath))
            {
                Current = new AppSettings();

                Save();

                Debug.WriteLine(
                    "[Settings] Default settings created.");

                return;
            }

            string json = File.ReadAllText(
                SettingsFilePath);

            Current =
                JsonSerializer.Deserialize<AppSettings>(
                    json,
                    _jsonOptions)
                ?? new AppSettings();

            Validate(Current);

            _settingsFileUnreadable = false;

            Debug.WriteLine(
                "[Settings] Settings loaded.");
        }
        catch (Exception ex)
        {
            AppLogger.Error("SettingsService.Load", ex);
            Debug.WriteLine(
                $"[Settings] Load failed: {ex.Message}");

            Current = new AppSettings();
            _settingsFileUnreadable = File.Exists(SettingsFilePath);
            if (_settingsFileUnreadable)
                TryPreserveUnreadableSettings();
        }
    }

    public void Save()
    {
        SaveToFile(Current);
    }

    private void SaveToFile(AppSettings settings)
    {
        try
        {
            Validate(settings);

            Directory.CreateDirectory(SettingsDirectory);

            if (_settingsFileUnreadable && !TryPreserveUnreadableSettings())
                throw new IOException("Cannot preserve unreadable settings before saving.");

            string json = JsonSerializer.Serialize(settings, _jsonOptions);
            string tempPath = SettingsFilePath + ".tmp";

            try
            {
                File.WriteAllText(tempPath, json);

                File.Move(
                    tempPath,
                    SettingsFilePath,
                    overwrite: true);

                Debug.WriteLine(
                    "[Settings] Settings saved.");
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); }
                    catch (Exception ex)
                    {
                        AppLogger.Error("SettingsService.CleanupTemp", ex);
                        Debug.WriteLine($"[Settings] Cleanup failed: {ex.Message}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("SettingsService.Save", ex);
            throw;
        }
    }

    private bool TryPreserveUnreadableSettings()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                _settingsFileUnreadable = false;
                return true;
            }

            string backup = SettingsFilePath + ".unreadable-" +
                DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" +
                Guid.NewGuid().ToString("N") + ".bak";
            File.Copy(SettingsFilePath, backup);
            _settingsFileUnreadable = false;
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("SettingsService.PreserveUnreadable", ex);
            return false;
        }
    }

    public void Update(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings snapshot = Clone(settings);

        Validate(snapshot);

        SaveToFile(snapshot);

        Current = snapshot;

        SettingsChanged?.Invoke(Current);
    }

    public void ResetToDefaults()
    {
        Update(new AppSettings());
    }

    public AppSettings CreateSnapshot()
    {
        return Clone(Current);
    }

    private static AppSettings Clone(
        AppSettings settings)
    {
        string json = JsonSerializer.Serialize(
            settings,
            _jsonOptions);

        return JsonSerializer.Deserialize<AppSettings>(
            json,
            _jsonOptions)
            ?? new AppSettings();
    }

    private static void Validate(
        AppSettings settings)
    {
        settings.TargetFps = Math.Clamp(
            settings.TargetFps,
            1,
            60);

        if (!Enum.IsDefined(settings.RendererMode))
        {
            settings.RendererMode = RendererMode.Auto;
        }

        settings.StaticPinHotkey = NormalizeHotkey(
            settings.StaticPinHotkey,
            "Ctrl+Shift+P");

        settings.LivePinHotkey = NormalizeHotkey(
            settings.LivePinHotkey,
            "Ctrl+Shift+L");

        settings.UnlockHotkey = NormalizeHotkey(
            settings.UnlockHotkey,
            "Ctrl+Shift+U");

        settings.ToggleVisibilityHotkey = NormalizeHotkey(
            settings.ToggleVisibilityHotkey,
            "Ctrl+Shift+H");

        settings.CloseAllHotkey = NormalizeHotkey(
            settings.CloseAllHotkey,
            "Ctrl+Shift+X");
    }

    private static string NormalizeHotkey(
        string? value,
        string defaultValue)
    {
        return string.IsNullOrWhiteSpace(value)
            ? defaultValue
            : value.Trim();
    }
}
