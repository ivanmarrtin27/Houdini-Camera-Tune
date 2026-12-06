namespace CameraTune.Presets;

/// <summary>Minimum v1 preset DSP parameters (SPEC §8.1).</summary>
public sealed class PresetParams
{
    /// <summary>Ceiling for correction; openness scales 0 → this value.</summary>
    public float StrengthMax { get; set; } = 0.5f;

    /// <summary>How fast pitch is pulled toward the target note (ms). Lower = harder snap.</summary>
    public float RetuneSpeedMs { get; set; } = 60f;

    /// <summary>Wet mix of corrected signal (0 = dry, 1 = full effect).</summary>
    public float DryWet { get; set; } = 0.8f;

    /// <summary>Optional musical key (e.g. "C"). Ignored when SnapMode is Chromatic.</summary>
    public string Key { get; set; } = "C";

    /// <summary>"major" / "minor" / unused for chromatic.</summary>
    public string Scale { get; set; } = "major";

    public SnapMode SnapMode { get; set; } = SnapMode.Chromatic;

    /// <summary>Extra shift in semitones applied with the correction.</summary>
    public float Transpose { get; set; }

    public PresetParams Clone() => new()
    {
        StrengthMax = StrengthMax,
        RetuneSpeedMs = RetuneSpeedMs,
        DryWet = DryWet,
        Key = Key,
        Scale = Scale,
        SnapMode = SnapMode,
        Transpose = Transpose
    };

    public void CopyFrom(PresetParams other)
    {
        StrengthMax = other.StrengthMax;
        RetuneSpeedMs = other.RetuneSpeedMs;
        DryWet = other.DryWet;
        Key = other.Key;
        Scale = other.Scale;
        SnapMode = other.SnapMode;
        Transpose = other.Transpose;
    }

    public void Clamp()
    {
        StrengthMax = Math.Clamp(StrengthMax, 0f, 1f);
        RetuneSpeedMs = Math.Clamp(RetuneSpeedMs, 1f, 300f);
        DryWet = Math.Clamp(DryWet, 0f, 1f);
        Transpose = Math.Clamp(Transpose, -12f, 12f);
        if (string.IsNullOrWhiteSpace(Key))
            Key = "C";
        Scale = string.Equals(Scale, "minor", StringComparison.OrdinalIgnoreCase) ? "minor" : "major";
    }
}

public enum SnapMode
{
    Chromatic,
    Scale
}
