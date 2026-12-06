namespace CameraTune.Vision.Calibration;

/// <summary>SPEC §8.3 calibration mapping for raw openness → [0,1].</summary>
public sealed class CalibrationData
{
    public int Version { get; set; } = 1;
    // Slightly tightened defaults after tip-center + tip-MCP blend (see OpennessCalculator).
    public float ClosedOpennessRaw { get; set; } = 0.42f;
    public float OpenOpennessRaw { get; set; } = 1.28f;
    public float Deadzone { get; set; } = 0.05f;
    public float SmoothingMs { get; set; } = 70f;
    public string UpdatedAt { get; set; } = string.Empty;

    public bool IsValid =>
        Version >= 1
        && OpenOpennessRaw > ClosedOpennessRaw + 0.05f
        && Deadzone is >= 0f and < 0.4f
        && SmoothingMs is >= 0f and <= 500f;

    public static CalibrationData CreateDefault() => new()
    {
        Version = 1,
        ClosedOpennessRaw = 0.42f,
        OpenOpennessRaw = 1.28f,
        Deadzone = 0.05f,
        SmoothingMs = 70f,
        UpdatedAt = DateTimeOffset.UtcNow.ToString("O")
    };
}
