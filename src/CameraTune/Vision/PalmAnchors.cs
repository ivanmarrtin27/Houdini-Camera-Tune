namespace CameraTune.Vision;

/// <summary>
/// SSD anchors for MediaPipe / OpenCV Zoo palm detector (192×192).
/// Fine: 24×24 × 2; coarse: 12×12 × 6 → 2016 anchors.
/// </summary>
public static class PalmAnchors
{
    private static readonly float[] Cached = Build();

    public static ReadOnlySpan<float> XyPairs => Cached;

    public static int Count => Cached.Length / 2;

    private static float[] Build()
    {
        var list = new float[2016 * 2];
        var i = 0;

        for (var y = 0; y < 24; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                var ax = (x + 0.5f) / 24f;
                var ay = (y + 0.5f) / 24f;
                for (var k = 0; k < 2; k++)
                {
                    list[i++] = ax;
                    list[i++] = ay;
                }
            }
        }

        for (var y = 0; y < 12; y++)
        {
            for (var x = 0; x < 12; x++)
            {
                var ax = (x + 0.5f) / 12f;
                var ay = (y + 0.5f) / 12f;
                for (var k = 0; k < 6; k++)
                {
                    list[i++] = ax;
                    list[i++] = ay;
                }
            }
        }

        return list;
    }
}
