using System.Diagnostics;
using CameraTune.Vision.Calibration;

namespace CameraTune.Vision;

/// <summary>
/// Openness + overlay state from MediaPipe Hands landmarks (WebView2 WASM host).
/// Zoo ONNX palm/pose is no longer the primary path — quality was insufficient.
/// </summary>
public sealed class HandLandmarkEngine : IDisposable
{
    private readonly OpennessCalculator _openness;
    private readonly object _sync = new();
    private readonly Stopwatch _frameWatch = Stopwatch.StartNew();
    private readonly Stopwatch _fpsWatch = Stopwatch.StartNew();
    private int _fpsFrames;
    private double _visionFps = 30;
    private bool _disposed;

    public HandLandmarkEngine(CalibrationData? calibration = null)
    {
        _openness = new OpennessCalculator(calibration ?? CalibrationStore.LoadOrDefault());
    }

    public CalibrationData Calibration
    {
        get
        {
            lock (_sync) return _openness.Calibration;
        }
        set
        {
            lock (_sync)
            {
                _openness.Calibration = value;
                _openness.ResetSmoothing();
            }
        }
    }

    /// <summary>Latest raw openness (pre-calibration map), for the wizard.</summary>
    public float LatestRawOpenness { get; private set; }

    public float LatestOpenness { get; private set; }

    public bool HandPresent { get; private set; }

    public HandDetectionResult? LatestResult { get; private set; }

    /// <summary>
    /// Apply 21 landmarks from MediaPipe Hands.
    /// Coordinates may be normalized [0,1] or pixels — openness is scale-invariant.
    /// </summary>
    public HandDetectionResult? ApplyLandmarks(
        HandLandmark[] landmarks,
        float confidence,
        float handednessScore,
        int frameWidth,
        int frameHeight,
        double? visionFps = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (landmarks.Length < HandLandmarkIds.Count)
            return ApplyLost();

        var wallDeltaMs = _frameWatch.Elapsed.TotalMilliseconds;
        _frameWatch.Restart();
        if (wallDeltaMs <= 0 || wallDeltaMs > 200)
            wallDeltaMs = 1000.0 / Math.Max(1.0, _visionFps);

        // Map normalized MediaPipe coords → pixel space for overlay math / bbox
        var pixelLandmarks = ToPixelSpace(landmarks, frameWidth, frameHeight);
        var bbox = BoundingBoxFromLandmarks(pixelLandmarks);

        var raw = OpennessCalculator.ComputeRaw(pixelLandmarks);
        float openness;
        lock (_sync)
            openness = _openness.MapAndSmooth(raw, handPresent: true, wallDeltaMs);

        HandPresent = true;
        LatestRawOpenness = raw;
        LatestOpenness = openness;
        OpennessBus.Publish(openness);

        if (visionFps is > 0)
            _visionFps = visionFps.Value;

        NoteFps();

        var result = new HandDetectionResult
        {
            Landmarks = pixelLandmarks,
            BoundingBox = bbox,
            Confidence = confidence,
            HandednessScore = handednessScore,
            RawOpenness = raw,
            Openness = openness,
            GestureLabel = OpennessCalculator.GestureFromOpenness(openness),
            VisionFps = _visionFps
        };
        LatestResult = result;
        return result;
    }

    public HandDetectionResult? ApplyLost()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var wallDeltaMs = _frameWatch.Elapsed.TotalMilliseconds;
        _frameWatch.Restart();
        if (wallDeltaMs <= 0 || wallDeltaMs > 200)
            wallDeltaMs = 1000.0 / Math.Max(1.0, _visionFps);

        HandPresent = false;
        LatestRawOpenness = 0f;
        float smoothed;
        lock (_sync)
            smoothed = _openness.MapAndSmooth(0f, handPresent: false, wallDeltaMs);
        LatestOpenness = smoothed;
        LatestResult = null;
        OpennessBus.Publish(0f);
        NoteFps();
        return null;
    }

    private void NoteFps()
    {
        _fpsFrames++;
        if (_fpsWatch.ElapsedMilliseconds >= 1000)
        {
            _visionFps = _fpsFrames * 1000.0 / _fpsWatch.ElapsedMilliseconds;
            _fpsFrames = 0;
            _fpsWatch.Restart();
        }
    }

    private static HandLandmark[] ToPixelSpace(HandLandmark[] landmarks, int width, int height)
    {
        if (width <= 1 || height <= 1)
            return landmarks;

        // Heuristic: MediaPipe Hands uses normalized [0,1]. If already in pixels, leave alone.
        var looksNormalized = true;
        for (var i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i].X > 1.5f || landmarks[i].Y > 1.5f)
            {
                looksNormalized = false;
                break;
            }
        }

        if (!looksNormalized)
            return landmarks;

        var result = new HandLandmark[landmarks.Length];
        for (var i = 0; i < landmarks.Length; i++)
        {
            var lm = landmarks[i];
            result[i] = new HandLandmark(lm.X * width, lm.Y * height, lm.Z * width);
        }

        return result;
    }

    private static System.Windows.Rect BoundingBoxFromLandmarks(HandLandmark[] landmarks)
    {
        float minX = float.MaxValue, minY = float.MaxValue;
        float maxX = float.MinValue, maxY = float.MinValue;
        foreach (var lm in landmarks)
        {
            minX = Math.Min(minX, lm.X);
            minY = Math.Min(minY, lm.Y);
            maxX = Math.Max(maxX, lm.X);
            maxY = Math.Max(maxY, lm.Y);
        }

        var bw = Math.Max(1f, maxX - minX);
        var bh = Math.Max(1f, maxY - minY);
        var padX = bw * 0.12f;
        var padY = bh * 0.12f;
        return new System.Windows.Rect(minX - padX, minY - padY, bw + 2 * padX, bh + 2 * padY);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        LatestResult = null;
        HandPresent = false;
        OpennessBus.Publish(0f);
    }
}
