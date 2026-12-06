using CameraTune.Vision.Calibration;

namespace CameraTune.Vision;

/// <summary>
/// Derives palm openness from MediaPipe landmarks (SPEC Appendix A) and
/// maps through calibration + EMA smoothing (F-V03, F-V06, F-V08).
/// </summary>
public sealed class OpennessCalculator
{
    private CalibrationData _calibration;
    private float _smoothed;
    private bool _hasSmoothed;

    public OpennessCalculator(CalibrationData? calibration = null)
    {
        _calibration = calibration ?? CalibrationData.CreateDefault();
    }

    public CalibrationData Calibration
    {
        get => _calibration;
        set => _calibration = value ?? CalibrationData.CreateDefault();
    }

    /// <summary>
    /// Scale-invariant raw openness.
    /// Mixes tip→palm-center distance (SPEC A) with tip→MCP extension so fists
    /// and open palms separate more cleanly under camera foreshortening.
    /// Typical range ~0.35 (fist) … ~1.4 (open); mapped by calibration.
    /// </summary>
    public static float ComputeRaw(ReadOnlySpan<HandLandmark> landmarks)
    {
        if (landmarks.Length < HandLandmarkIds.Count)
            return 0f;

        float cx = 0, cy = 0;
        foreach (var id in HandLandmarkIds.PalmBasis)
        {
            cx += landmarks[id].X;
            cy += landmarks[id].Y;
        }

        cx /= HandLandmarkIds.PalmBasis.Length;
        cy /= HandLandmarkIds.PalmBasis.Length;

        var wrist = landmarks[HandLandmarkIds.Wrist];
        var midMcp = landmarks[HandLandmarkIds.MiddleMcp];
        var handSize = Hypot(midMcp.X - wrist.X, midMcp.Y - wrist.Y);
        if (handSize < 1e-3f)
            return 0f;

        // Tip → palm center (SPEC Appendix A)
        float tipCenterSum = 0f;
        foreach (var tipId in HandLandmarkIds.FingerTips)
        {
            var tip = landmarks[tipId];
            tipCenterSum += Hypot(tip.X - cx, tip.Y - cy);
        }

        var tipCenterNorm = (tipCenterSum / HandLandmarkIds.FingerTips.Length) / handSize;

        // Tip → corresponding MCP extension (more stable when palm faces camera edge-on)
        float tipMcpSum = 0f;
        tipMcpSum += Hypot(
            landmarks[HandLandmarkIds.ThumbTip].X - landmarks[HandLandmarkIds.ThumbMcp].X,
            landmarks[HandLandmarkIds.ThumbTip].Y - landmarks[HandLandmarkIds.ThumbMcp].Y);
        tipMcpSum += Hypot(
            landmarks[HandLandmarkIds.IndexTip].X - landmarks[HandLandmarkIds.IndexMcp].X,
            landmarks[HandLandmarkIds.IndexTip].Y - landmarks[HandLandmarkIds.IndexMcp].Y);
        tipMcpSum += Hypot(
            landmarks[HandLandmarkIds.MiddleTip].X - landmarks[HandLandmarkIds.MiddleMcp].X,
            landmarks[HandLandmarkIds.MiddleTip].Y - landmarks[HandLandmarkIds.MiddleMcp].Y);
        tipMcpSum += Hypot(
            landmarks[HandLandmarkIds.RingTip].X - landmarks[HandLandmarkIds.RingMcp].X,
            landmarks[HandLandmarkIds.RingTip].Y - landmarks[HandLandmarkIds.RingMcp].Y);
        tipMcpSum += Hypot(
            landmarks[HandLandmarkIds.PinkyTip].X - landmarks[HandLandmarkIds.PinkyMcp].X,
            landmarks[HandLandmarkIds.PinkyTip].Y - landmarks[HandLandmarkIds.PinkyMcp].Y);

        var tipMcpNorm = (tipMcpSum / 5f) / handSize;

        // Weighted blend keeps roughly the same numeric band as the old tip-center metric
        // so existing calibrations remain usable; tip-MCP adds edge-on robustness.
        return 0.55f * tipCenterNorm + 0.45f * tipMcpNorm;
    }

    public float MapAndSmooth(float raw, bool handPresent, double deltaMs)
    {
        if (!handPresent)
        {
            _smoothed = 0f;
            _hasSmoothed = true;
            return 0f;
        }

        var mapped = MapRaw(raw, _calibration);

        if (!_hasSmoothed)
        {
            _smoothed = mapped;
            _hasSmoothed = true;
            return _smoothed;
        }

        var tau = Math.Max(1.0, _calibration.SmoothingMs);
        var alpha = 1.0 - Math.Exp(-Math.Max(1.0, deltaMs) / tau);
        _smoothed = (float)(alpha * mapped + (1.0 - alpha) * _smoothed);
        return _smoothed;
    }

    public void ResetSmoothing()
    {
        _hasSmoothed = false;
        _smoothed = 0f;
    }

    public static float MapRaw(float raw, CalibrationData cal)
    {
        var span = cal.OpenOpennessRaw - cal.ClosedOpennessRaw;
        if (span < 1e-4f)
            return 0f;

        var t = (raw - cal.ClosedOpennessRaw) / span;
        t = Math.Clamp(t, 0f, 1f);

        // Deadzone near 0 and 1
        var dz = Math.Clamp(cal.Deadzone, 0f, 0.4f);
        if (t <= dz)
            return 0f;
        if (t >= 1f - dz)
            return 1f;

        return (t - dz) / (1f - 2f * dz);
    }

    public static string GestureFromOpenness(float openness)
    {
        if (openness <= 0.30f) return "Closed_Fist";
        if (openness >= 0.70f) return "Open_Palm";
        return "Partial";
    }

    private static float Hypot(float x, float y) => MathF.Sqrt(x * x + y * y);
}
