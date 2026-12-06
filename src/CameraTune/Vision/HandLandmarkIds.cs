namespace CameraTune.Vision;

/// <summary>MediaPipe Hands 21-landmark topology.</summary>
public static class HandLandmarkIds
{
    public const int Wrist = 0;
    public const int ThumbCmc = 1;
    public const int ThumbMcp = 2;
    public const int ThumbIp = 3;
    public const int ThumbTip = 4;
    public const int IndexMcp = 5;
    public const int IndexPip = 6;
    public const int IndexDip = 7;
    public const int IndexTip = 8;
    public const int MiddleMcp = 9;
    public const int MiddlePip = 10;
    public const int MiddleDip = 11;
    public const int MiddleTip = 12;
    public const int RingMcp = 13;
    public const int RingPip = 14;
    public const int RingDip = 15;
    public const int RingTip = 16;
    public const int PinkyMcp = 17;
    public const int PinkyPip = 18;
    public const int PinkyDip = 19;
    public const int PinkyTip = 20;

    public const int Count = 21;

    /// <summary>Skeleton edges for overlay (parent → child).</summary>
    public static readonly (int From, int To)[] Connections =
    [
        (0, 1), (1, 2), (2, 3), (3, 4),
        (0, 5), (5, 6), (6, 7), (7, 8),
        (0, 9), (9, 10), (10, 11), (11, 12),
        (0, 13), (13, 14), (14, 15), (15, 16),
        (0, 17), (17, 18), (18, 19), (19, 20),
        (5, 9), (9, 13), (13, 17)
    ];

    public static readonly int[] FingerTips = [ThumbTip, IndexTip, MiddleTip, RingTip, PinkyTip];
    public static readonly int[] PalmBasis = [Wrist, IndexMcp, MiddleMcp, RingMcp, PinkyMcp];
}
