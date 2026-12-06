using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace CameraTune.Vision;

/// <summary>
/// MediaPipe palm detector via ONNX Runtime (OpenCV Zoo 2023feb model).
/// Output per palm: [x1,y1,x2,y2, 7×(lx,ly), score] — 19 floats.
/// </summary>
public sealed class PalmDetector : IDisposable
{
    private const int InputSize = 192;
    private const string InputName = "input_1";

    private readonly InferenceSession _session;
    private readonly float _scoreThreshold;
    private readonly float _nmsThreshold;
    private readonly float[] _inputBuffer = new float[1 * InputSize * InputSize * 3];
    private bool _disposed;

    public PalmDetector(string modelPath, float scoreThreshold = 0.48f, float nmsThreshold = 0.3f)
    {
        // Slightly below OpenCV Zoo demo (0.6) so side/edge palms still trigger tracking.
        _scoreThreshold = scoreThreshold;
        _nmsThreshold = nmsThreshold;
        var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            InterOpNumThreads = 1,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4)
        };
        _session = new InferenceSession(modelPath, options);
    }

    /// <summary>Returns up to <paramref name="maxHands"/> palms sorted by score (desc).</summary>
    public List<float[]> Detect(Mat bgrImage, int maxHands = 1)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (bgrImage.Empty())
            return [];

        var (padX, padY) = FillInputTensor(bgrImage);
        var tensor = new DenseTensor<float>(_inputBuffer, [1, InputSize, InputSize, 3]);
        var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor(InputName, tensor) };

        using var results = _session.Run(inputs);
        var boxOut = results.First(r => r.Name == "Identity").AsEnumerable<float>().ToArray();
        var scoreOut = results.First(r => r.Name == "Identity_1").AsEnumerable<float>().ToArray();

        return Postprocess(boxOut, scoreOut, bgrImage.Width, bgrImage.Height, padX, padY, maxHands);
    }

    private (float padX, float padY) FillInputTensor(Mat bgr)
    {
        var scale = Math.Min((float)InputSize / bgr.Width, (float)InputSize / bgr.Height);
        var newW = Math.Max(1, (int)(bgr.Width * scale));
        var newH = Math.Max(1, (int)(bgr.Height * scale));
        var padW = InputSize - newW;
        var padH = InputSize - newH;
        var padLeft = padW / 2;
        var padTop = padH / 2;

        using var resized = new Mat();
        Cv2.Resize(bgr, resized, new Size(newW, newH), 0, 0, InterpolationFlags.Linear);

        using var padded = new Mat();
        Cv2.CopyMakeBorder(
            resized, padded,
            padTop, padH - padTop,
            padLeft, padW - padLeft,
            BorderTypes.Constant,
            Scalar.Black);

        using var rgb = new Mat();
        Cv2.CvtColor(padded, rgb, ColorConversionCodes.BGR2RGB);
        rgb.ConvertTo(rgb, MatType.CV_32FC3, 1.0 / 255.0);
        PackRgbFloatNhwc(rgb, _inputBuffer);

        // pad bias in original image coords (OpenCV Zoo convention)
        var padXOrig = padLeft / scale;
        var padYOrig = padTop / scale;
        return (padXOrig, padYOrig);
    }

    private List<float[]> Postprocess(
        float[] boxes,
        float[] scores,
        int origW,
        int origH,
        float padX,
        float padY,
        int maxHands)
    {
        var side = Math.Max(origW, origH);
        var anchors = PalmAnchors.XyPairs;
        var candidates = new List<(float Score, float[] Row)>(64);

        for (var i = 0; i < 2016; i++)
        {
            var logit = scores[i];
            var score = 1f / (1f + MathF.Exp(-logit));
            if (score < _scoreThreshold)
                continue;

            var baseIdx = i * 18;
            var ax = anchors[i * 2];
            var ay = anchors[i * 2 + 1];

            var cx = boxes[baseIdx] / InputSize;
            var cy = boxes[baseIdx + 1] / InputSize;
            var bw = boxes[baseIdx + 2] / InputSize;
            var bh = boxes[baseIdx + 3] / InputSize;

            var x1 = (cx - bw * 0.5f + ax) * side - padX;
            var y1 = (cy - bh * 0.5f + ay) * side - padY;
            var x2 = (cx + bw * 0.5f + ax) * side - padX;
            var y2 = (cy + bh * 0.5f + ay) * side - padY;

            x1 = Math.Clamp(x1, 0, origW - 1);
            y1 = Math.Clamp(y1, 0, origH - 1);
            x2 = Math.Clamp(x2, 0, origW - 1);
            y2 = Math.Clamp(y2, 0, origH - 1);
            if (x2 - x1 < 12 || y2 - y1 < 12)
                continue;

            var row = new float[19];
            row[0] = x1;
            row[1] = y1;
            row[2] = x2;
            row[3] = y2;

            for (var j = 0; j < 7; j++)
            {
                var lx = boxes[baseIdx + 4 + j * 2] / InputSize + ax;
                var ly = boxes[baseIdx + 5 + j * 2] / InputSize + ay;
                lx = lx * side - padX;
                ly = ly * side - padY;
                row[4 + j * 2] = Math.Clamp(lx, 0, origW - 1);
                row[4 + j * 2 + 1] = Math.Clamp(ly, 0, origH - 1);
            }

            row[18] = score;
            candidates.Add((score, row));
        }

        if (candidates.Count == 0)
            return [];

        candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
        var kept = Nms(candidates, _nmsThreshold, maxHands);
        return kept;
    }

    private static List<float[]> Nms(List<(float Score, float[] Row)> sorted, float iouThresh, int maxHands)
    {
        var selected = new List<float[]>();
        var suppressed = new bool[sorted.Count];

        for (var i = 0; i < sorted.Count && selected.Count < maxHands; i++)
        {
            if (suppressed[i])
                continue;

            selected.Add(sorted[i].Row);
            var a = sorted[i].Row;

            for (var j = i + 1; j < sorted.Count; j++)
            {
                if (suppressed[j])
                    continue;
                if (IoU(a, sorted[j].Row) >= iouThresh)
                    suppressed[j] = true;
            }
        }

        return selected;
    }

    internal static unsafe void PackRgbFloatNhwc(Mat rgbFloat, float[] dest)
    {
        if (!rgbFloat.IsContinuous())
            throw new InvalidOperationException("Expected continuous Mat for tensor pack.");

        var count = InputSize * InputSize * 3;
        var src = (float*)rgbFloat.Data;
        for (var i = 0; i < count; i++)
            dest[i] = src[i];
    }

    private static float IoU(float[] a, float[] b)
    {
        var x1 = Math.Max(a[0], b[0]);
        var y1 = Math.Max(a[1], b[1]);
        var x2 = Math.Min(a[2], b[2]);
        var y2 = Math.Min(a[3], b[3]);
        var inter = Math.Max(0, x2 - x1) * Math.Max(0, y2 - y1);
        if (inter <= 0)
            return 0f;
        var areaA = Math.Max(0, a[2] - a[0]) * Math.Max(0, a[3] - a[1]);
        var areaB = Math.Max(0, b[2] - b[0]) * Math.Max(0, b[3] - b[1]);
        return inter / (areaA + areaB - inter + 1e-6f);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _session.Dispose();
    }
}
