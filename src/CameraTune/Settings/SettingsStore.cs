using System.IO;
using System.Text.Json;

namespace CameraTune.Settings;

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly object Gate = new();
    private static AppSettings? _cached;

    public static string AppDataDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CameraTune");

    public static string SettingsPath => Path.Combine(AppDataDirectory, "settings.json");

    public static AppSettings LoadOrDefault()
    {
        lock (Gate)
        {
            if (_cached is not null)
                return Clone(_cached);

            try
            {
                if (!File.Exists(SettingsPath))
                {
                    _cached = new AppSettings();
                    return Clone(_cached);
                }

                var json = File.ReadAllText(SettingsPath);
                _cached = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                Normalize(_cached);
                return Clone(_cached);
            }
            catch
            {
                _cached = new AppSettings();
                return Clone(_cached);
            }
        }
    }

    /// <summary>Current in-memory snapshot without re-reading disk (after Save).</summary>
    public static AppSettings Current
    {
        get
        {
            lock (Gate)
            {
                _cached ??= LoadOrDefaultUnlocked();
                return Clone(_cached);
            }
        }
    }

    public static void Save(AppSettings settings)
    {
        lock (Gate)
        {
            Normalize(settings);
            _cached = Clone(settings);
            try
            {
                Directory.CreateDirectory(AppDataDirectory);
                var json = JsonSerializer.Serialize(_cached, JsonOptions);
                File.WriteAllText(SettingsPath, json);
            }
            catch
            {
                // Best-effort persistence.
            }
        }
    }

    public static void Update(Action<AppSettings> mutate)
    {
        lock (Gate)
        {
            _cached ??= LoadOrDefaultUnlocked();
            mutate(_cached);
            Normalize(_cached);
            try
            {
                Directory.CreateDirectory(AppDataDirectory);
                var json = JsonSerializer.Serialize(_cached, JsonOptions);
                File.WriteAllText(SettingsPath, json);
            }
            catch
            {
                // Best-effort.
            }
        }
    }

    public static void SaveLastPresetId(string presetId)
        => Update(s => s.LastPresetId = presetId);

    public static void SaveLanguage(string language)
        => Update(s => s.Language = language is "en" ? "en" : "es");

    public static void SavePanelCollapsed(bool collapsed)
        => Update(s => s.PanelCollapsed = collapsed);

    private static AppSettings LoadOrDefaultUnlocked()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new AppSettings();

            var json = File.ReadAllText(SettingsPath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            Normalize(loaded);
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static void Normalize(AppSettings s)
    {
        s.Language = s.Language is "en" ? "en" : "es";
        s.Audio ??= new AudioSettings();
        s.Video ??= new VideoSettings();
        s.Ui ??= new UiSettings();
        s.Audio.WasapiMode = string.Equals(s.Audio.WasapiMode, "exclusive", StringComparison.OrdinalIgnoreCase)
            ? "exclusive"
            : "shared";
        s.Audio.CaptureBufferMs = Math.Clamp(s.Audio.CaptureBufferMs, 5, 200);
        s.Audio.OutputLatencyMs = Math.Clamp(s.Audio.OutputLatencyMs, 10, 200);
        if (string.IsNullOrWhiteSpace(s.LastPresetId))
            s.LastPresetId = "natural";
    }

    private static AppSettings Clone(AppSettings s) => new()
    {
        Language = s.Language,
        PanelCollapsed = s.PanelCollapsed,
        LastPresetId = s.LastPresetId,
        Audio = new AudioSettings
        {
            InputDeviceId = s.Audio.InputDeviceId,
            OutputDeviceId = s.Audio.OutputDeviceId,
            CaptureBufferMs = s.Audio.CaptureBufferMs,
            OutputLatencyMs = s.Audio.OutputLatencyMs,
            WasapiMode = s.Audio.WasapiMode
        },
        Video = new VideoSettings
        {
            DeviceId = s.Video.DeviceId,
            Mirror = s.Video.Mirror
        },
        Ui = new UiSettings
        {
            Accent = s.Ui.Accent,
            ShowSkeleton = s.Ui.ShowSkeleton,
            ShowFps = s.Ui.ShowFps
        }
    };
}
