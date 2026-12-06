namespace CameraTune.Settings;

/// <summary>Persisted app preferences (%AppData%\CameraTune\settings.json) — SPEC §8.2.</summary>
public sealed class AppSettings
{
    public string Language { get; set; } = "es";
    public bool PanelCollapsed { get; set; }
    public string LastPresetId { get; set; } = "natural";

    public AudioSettings Audio { get; set; } = new();
    public VideoSettings Video { get; set; } = new();
    public UiSettings Ui { get; set; } = new();
}

public sealed class AudioSettings
{
    public string? InputDeviceId { get; set; }
    public string? OutputDeviceId { get; set; }
    public int CaptureBufferMs { get; set; } = 20;
    public int OutputLatencyMs { get; set; } = 40;
    /// <summary>"shared" (default) or "exclusive".</summary>
    public string WasapiMode { get; set; } = "shared";
}

public sealed class VideoSettings
{
    public string? DeviceId { get; set; }
    public bool Mirror { get; set; } = true;
}

public sealed class UiSettings
{
    public string Accent { get; set; } = "green";
    public bool ShowSkeleton { get; set; } = true;
    public bool ShowFps { get; set; }
}
