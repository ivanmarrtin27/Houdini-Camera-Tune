namespace CameraTune.Vision;

/// <summary>
/// Lock-free openness publish for the audio engine (SPEC §9).
/// Vision writes; PitchCorrector reads without blocking the UI thread.
/// </summary>
public static class OpennessBus
{
    private static float _openness;
    private static int _publishCount;

    /// <summary>Smoothed calibrated openness in [0, 1]. No hand → 0.</summary>
    public static float Current => Volatile.Read(ref _openness);

    /// <summary>Monotonic publish counter (diagnostics — audio/UI can detect a live bus).</summary>
    public static int PublishCount => Volatile.Read(ref _publishCount);

    public static void Publish(float openness)
    {
        var clamped = openness < 0f ? 0f : openness > 1f ? 1f : openness;
        Volatile.Write(ref _openness, clamped);
        Interlocked.Increment(ref _publishCount);
    }
}
