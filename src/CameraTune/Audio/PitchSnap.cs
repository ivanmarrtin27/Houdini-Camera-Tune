namespace CameraTune.Audio;

/// <summary>Snap a detected Hz frequency to chromatic or diatonic scale targets.</summary>
internal static class PitchSnap
{
    private static readonly int[] MajorIntervals = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] MinorIntervals = [0, 2, 3, 5, 7, 8, 10];

    /// <summary>Returns target frequency nearest to <paramref name="hz"/> under the snap rules.</summary>
    public static float SnapHz(float hz, SnapTarget target)
    {
        if (hz < 40f || hz > 1200f || float.IsNaN(hz) || float.IsInfinity(hz))
            return hz;

        var midi = HzToMidi(hz);
        float snappedMidi = target.Mode switch
        {
            SnapModeKind.Scale => SnapMidiToScale(midi, target.RootMidiPc, target.IsMinor),
            _ => MathF.Round(midi)
        };

        return MidiToHz(snappedMidi);
    }

    public static float HzToMidi(float hz) => 69f + 12f * MathF.Log2(hz / 440f);

    public static float MidiToHz(float midi) => 440f * MathF.Pow(2f, (midi - 69f) / 12f);

    private static float SnapMidiToScale(float midi, int rootPc, bool minor)
    {
        var intervals = minor ? MinorIntervals : MajorIntervals;
        var octave = MathF.Floor(midi / 12f);
        var pc = midi - octave * 12f;

        float best = midi;
        var bestDist = float.MaxValue;
        foreach (var iv in intervals)
        {
            var notePc = (rootPc + iv) % 12;
            // consider nearest octave wrapping
            for (var o = -1; o <= 1; o++)
            {
                var candidate = (octave + o) * 12f + notePc;
                var dist = MathF.Abs(candidate - midi);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = candidate;
                }
            }
        }

        return best;
    }

    public static int KeyToPitchClass(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return 0;

        return key.Trim().ToUpperInvariant() switch
        {
            "C" => 0,
            "C#" or "DB" => 1,
            "D" => 2,
            "D#" or "EB" => 3,
            "E" => 4,
            "F" => 5,
            "F#" or "GB" => 6,
            "G" => 7,
            "G#" or "AB" => 8,
            "A" => 9,
            "A#" or "BB" => 10,
            "B" => 11,
            _ => 0
        };
    }
}

internal enum SnapModeKind
{
    Chromatic,
    Scale
}

internal readonly struct SnapTarget
{
    public SnapModeKind Mode { get; init; }
    public int RootMidiPc { get; init; }
    public bool IsMinor { get; init; }

    public static SnapTarget Chromatic => new() { Mode = SnapModeKind.Chromatic };

    public static SnapTarget FromKeyScale(string key, string scale)
        => new()
        {
            Mode = SnapModeKind.Scale,
            RootMidiPc = PitchSnap.KeyToPitchClass(key),
            IsMinor = scale.Contains("min", StringComparison.OrdinalIgnoreCase)
        };
}
