using System.Windows;

namespace CameraTune.Vision;

public readonly struct HandLandmark
{
    public HandLandmark(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public float X { get; }
    public float Y { get; }
    public float Z { get; }

    public Point ToPoint() => new(X, Y);
}

/// <summary>One detected hand for a video frame (image-space coordinates).</summary>
public sealed class HandDetectionResult
{
    public required HandLandmark[] Landmarks { get; init; }
    public required Rect BoundingBox { get; init; }
    public float Confidence { get; init; }
    public float HandednessScore { get; init; }
    public bool IsRightHand => HandednessScore > 0.5f;
    public string HandednessLabel => IsRightHand ? "Right" : "Left";
    public float RawOpenness { get; init; }
    public float Openness { get; init; }
    public string GestureLabel { get; init; } = "Open_Palm";
    public double VisionFps { get; init; }

    public string OverlayLabel => $"{HandednessLabel} {GestureLabel} ({Openness:0.00})";
}
