using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace CameraTune.Vision;

/// <summary>
/// MediaPipe hand landmark model (OpenCV Zoo). Takes a palm detection row and returns 21 landmarks.
/// Port of opencv_zoo mp_handpose.py using ONNX Runtime.
/// </summary>
public sealed class HandPoseEstimator : IDisposable
{
    private const int InputSize = 224;
    private const string InputName = "input_1";
    private const int PalmBaseIdx = 0;
    private const int MiddleFingerBaseIdx = 2;
    private const double PalmBoxPreEnlarge = 4.0;
    private const double PalmBoxEnlarge = 3.0;
    private const double HandBoxEnlarge = 1.65;

    private readonly InferenceSession _session;
    private readonly float _confThreshold;
    private readonly float[] _inputBuffer = new float[1 * InputSize * InputSize * 3];
    private bool _disposed;

    public HandPoseEstimator(string modelPath, float confThreshold = 0.62f)
    {
        // Below Zoo default (0.8) so tracking survives partial occlusion / motion blur;
        // HandLandmarkEngine still clears after MaxMissStreak failures.
        _confThreshold = confThreshold;
        var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            InterOpNumThreads = 1,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4)
        };
        _session = new InferenceSession(modelPath, options);
    }

    /// <summary>
    /// Estimate landmarks for one palm. Palm row: [x1,y1,x2,y2, 7×(lx,ly), score].
    /// </summary>
    public HandPoseOutput? Estimate(Mat bgrImage, float[] palm)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (bgrImage.Empty() || palm.Length < 19)
            return null;

        if (!TryPreprocess(bgrImage, palm, out var context))
            return null;

        try
        {
            var tensor = new DenseTensor<float>(_inputBuffer, [1, InputSize, InputSize, 3]);
            var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor(InputName, tensor) };

            using var results = _session.Run(inputs);
            var landmarksOut = results.First(r => r.Name == "Identity").AsEnumerable<float>().ToArray();
            var conf = results.First(r => r.Name == "Identity_1").AsEnumerable<float>().First();
            var handedness = results.First(r => r.Name == "Identity_2").AsEnumerable<float>().First();

            if (conf < _confThreshold)
                return null;

            return Postprocess(landmarksOut, conf, handedness, context);
        }
        finally
        {
            context.Dispose();
        }
    }

    private bool TryPreprocess(Mat image, float[] palm, out PoseContext context)
    {
        context = new PoseContext();

        var palmBbox = new[]
        {
            new Point2f(palm[0], palm[1]),
            new Point2f(palm[2], palm[3])
        };

        using var crop1 = CropAndPadFromPalm(image, palmBbox, forRotation: true, out var bias1, out _);
        if (crop1.Empty())
            return false;

        using var rgb = new Mat();
        Cv2.CvtColor(crop1, rgb, ColorConversionCodes.BGR2RGB);

        var padBias = new Point2f(bias1.X, bias1.Y);
        var palmBboxLocal = new[]
        {
            new Point2f(palmBbox[0].X - padBias.X, palmBbox[0].Y - padBias.Y),
            new Point2f(palmBbox[1].X - padBias.X, palmBbox[1].Y - padBias.Y)
        };

        var palmLm = new Point2f[7];
        for (var i = 0; i < 7; i++)
        {
            palmLm[i] = new Point2f(
                palm[4 + i * 2] - padBias.X,
                palm[4 + i * 2 + 1] - padBias.Y);
        }

        var p1 = palmLm[PalmBaseIdx];
        var p2 = palmLm[MiddleFingerBaseIdx];
        var radians = Math.PI / 2 - Math.Atan2(-(p2.Y - p1.Y), p2.X - p1.X);
        radians -= 2 * Math.PI * Math.Floor((radians + Math.PI) / (2 * Math.PI));
        var angle = radians * 180.0 / Math.PI;

        var center = new Point2f(
            (palmBboxLocal[0].X + palmBboxLocal[1].X) * 0.5f,
            (palmBboxLocal[0].Y + palmBboxLocal[1].Y) * 0.5f);

        using var rotationMatrix = Cv2.GetRotationMatrix2D(center, angle, 1.0);
        using var rotated = new Mat();
        Cv2.WarpAffine(rgb, rotated, rotationMatrix, new Size(rgb.Width, rgb.Height));

        var rotatedLm = new Point2f[7];
        var r00 = rotationMatrix.At<double>(0, 0);
        var r01 = rotationMatrix.At<double>(0, 1);
        var r02 = rotationMatrix.At<double>(0, 2);
        var r10 = rotationMatrix.At<double>(1, 0);
        var r11 = rotationMatrix.At<double>(1, 1);
        var r12 = rotationMatrix.At<double>(1, 2);

        for (var i = 0; i < 7; i++)
        {
            rotatedLm[i] = new Point2f(
                (float)(r00 * palmLm[i].X + r01 * palmLm[i].Y + r02),
                (float)(r10 * palmLm[i].X + r11 * palmLm[i].Y + r12));
        }

        var minX = rotatedLm.Min(p => p.X);
        var minY = rotatedLm.Min(p => p.Y);
        var maxX = rotatedLm.Max(p => p.X);
        var maxY = rotatedLm.Max(p => p.Y);
        var rotatedPalmBbox = new[]
        {
            new Point2f(minX, minY),
            new Point2f(maxX, maxY)
        };

        using var crop2 = CropAndPadFromPalm(rotated, rotatedPalmBbox, forRotation: false, out _, out var finalBbox);
        if (crop2.Empty() || crop2.Width < 8 || crop2.Height < 8)
            return false;

        using var resized = new Mat();
        Cv2.Resize(crop2, resized, new Size(InputSize, InputSize), 0, 0, InterpolationFlags.Area);
        resized.ConvertTo(resized, MatType.CV_32FC3, 1.0 / 255.0);
        PackRgbFloatNhwc(resized, _inputBuffer);

        context.Angle = angle;
        context.PadBias = padBias;
        context.RotatedPalmBbox = finalBbox;
        context.R00 = r00;
        context.R01 = r01;
        context.R02 = r02;
        context.R10 = r10;
        context.R11 = r11;
        context.R12 = r12;
        return true;
    }

    private static Mat CropAndPadFromPalm(
        Mat image,
        Point2f[] palmBbox,
        bool forRotation,
        out Point bias,
        out Point2f[] outBbox)
    {
        var wh = new Point2f(
            palmBbox[1].X - palmBbox[0].X,
            palmBbox[1].Y - palmBbox[0].Y);

        var shiftY = forRotation ? 0.0 : -0.4;
        var shifted = new[]
        {
            new Point2f(palmBbox[0].X + (float)(wh.X * 0.0), palmBbox[0].Y + (float)(wh.Y * shiftY)),
            new Point2f(palmBbox[1].X + (float)(wh.X * 0.0), palmBbox[1].Y + (float)(wh.Y * shiftY))
        };

        var center = new Point2f(
            (shifted[0].X + shifted[1].X) * 0.5f,
            (shifted[0].Y + shifted[1].Y) * 0.5f);
        var wh2 = new Point2f(shifted[1].X - shifted[0].X, shifted[1].Y - shifted[0].Y);
        var enlarge = forRotation ? PalmBoxPreEnlarge : PalmBoxEnlarge;
        var half = new Point2f((float)(wh2.X * enlarge / 2), (float)(wh2.Y * enlarge / 2));

        var box = new[]
        {
            new Point2f(center.X - half.X, center.Y - half.Y),
            new Point2f(center.X + half.X, center.Y + half.Y)
        };

        box[0].X = Math.Clamp(box[0].X, 0, image.Width);
        box[0].Y = Math.Clamp(box[0].Y, 0, image.Height);
        box[1].X = Math.Clamp(box[1].X, 0, image.Width);
        box[1].Y = Math.Clamp(box[1].Y, 0, image.Height);

        var x = (int)box[0].X;
        var y = (int)box[0].Y;
        var w = Math.Max(1, (int)box[1].X - x);
        var h = Math.Max(1, (int)box[1].Y - y);
        w = Math.Min(w, image.Width - x);
        h = Math.Min(h, image.Height - y);

        using var roi = new Mat(image, new Rect(x, y, w, h));
        var cropped = roi.Clone();

        // Clipped bbox before padding — used for landmark scale/center (OpenCV Zoo)
        outBbox = new[]
        {
            new Point2f(x, y),
            new Point2f(x + w, y + h)
        };

        int sideLen;
        if (forRotation)
            sideLen = (int)Math.Sqrt(cropped.Width * cropped.Width + cropped.Height * cropped.Height);
        else
            sideLen = Math.Max(cropped.Width, cropped.Height);

        sideLen = Math.Max(sideLen, 1);
        var padH = sideLen - cropped.Height;
        var padW = sideLen - cropped.Width;
        var left = padW / 2;
        var top = padH / 2;
        var right = padW - left;
        var bottom = padH - top;

        Cv2.CopyMakeBorder(cropped, cropped, top, bottom, left, right, BorderTypes.Constant, Scalar.Black);
        bias = new Point(x - left, y - top);
        return cropped;
    }

    private HandPoseOutput Postprocess(float[] landmarksFlat, float conf, float handedness, PoseContext ctx)
    {
        var landmarks = new HandLandmark[21];
        var half = InputSize / 2f;
        var wh = new Point2f(
            ctx.RotatedPalmBbox[1].X - ctx.RotatedPalmBbox[0].X,
            ctx.RotatedPalmBbox[1].Y - ctx.RotatedPalmBbox[0].Y);
        var maxScale = Math.Max(wh.X / InputSize, wh.Y / InputSize);

        // Scale from model space
        var scaled = new Point2f[21];
        var depths = new float[21];
        for (var i = 0; i < 21; i++)
        {
            var x = (landmarksFlat[i * 3] - half) * maxScale;
            var y = (landmarksFlat[i * 3 + 1] - half) * maxScale;
            depths[i] = landmarksFlat[i * 3 + 2] * maxScale;
            scaled[i] = new Point2f(x, y);
        }

        // Rotate by +angle around origin (Python: landmarks @ R[:, :2])
        using var coordsRot = Cv2.GetRotationMatrix2D(new Point2f(0, 0), ctx.Angle, 1.0);
        var cr00 = coordsRot.At<double>(0, 0);
        var cr01 = coordsRot.At<double>(0, 1);
        var cr10 = coordsRot.At<double>(1, 0);
        var cr11 = coordsRot.At<double>(1, 1);

        var rotatedLm = new Point2f[21];
        for (var i = 0; i < 21; i++)
        {
            rotatedLm[i] = new Point2f(
                (float)(scaled[i].X * cr00 + scaled[i].Y * cr01),
                (float)(scaled[i].X * cr10 + scaled[i].Y * cr11));
        }

        // Invert the warpAffine rotation
        var rotComp00 = ctx.R00;
        var rotComp01 = ctx.R10;
        var rotComp10 = ctx.R01;
        var rotComp11 = ctx.R11;
        var invTx = -(rotComp00 * ctx.R02 + rotComp01 * ctx.R12);
        var invTy = -(rotComp10 * ctx.R02 + rotComp11 * ctx.R12);

        var center = new Point2f(
            (ctx.RotatedPalmBbox[0].X + ctx.RotatedPalmBbox[1].X) * 0.5f,
            (ctx.RotatedPalmBbox[0].Y + ctx.RotatedPalmBbox[1].Y) * 0.5f);

        var originalCenter = new Point2f(
            (float)(rotComp00 * center.X + rotComp01 * center.Y + invTx),
            (float)(rotComp10 * center.X + rotComp11 * center.Y + invTy));

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (var i = 0; i < 21; i++)
        {
            var x = rotatedLm[i].X + originalCenter.X + ctx.PadBias.X;
            var y = rotatedLm[i].Y + originalCenter.Y + ctx.PadBias.Y;
            landmarks[i] = new HandLandmark(x, y, depths[i]);
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        // Enlarge bbox slightly (OpenCV Zoo hand box)
        var bw = maxX - minX;
        var bh = maxY - minY;
        var shiftY = -0.1f * bh;
        minY += shiftY;
        maxY += shiftY;
        var cx = (minX + maxX) * 0.5f;
        var cy = (minY + maxY) * 0.5f;
        var halfW = bw * (float)HandBoxEnlarge * 0.5f;
        var halfH = bh * (float)HandBoxEnlarge * 0.5f;

        return new HandPoseOutput
        {
            Landmarks = landmarks,
            BoundingBox = new Rect2f(cx - halfW, cy - halfH, halfW * 2, halfH * 2),
            Confidence = conf,
            HandednessScore = handedness
        };
    }

    private static unsafe void PackRgbFloatNhwc(Mat rgbFloat, float[] dest)
    {
        if (!rgbFloat.IsContinuous())
            throw new InvalidOperationException("Expected continuous Mat for tensor pack.");

        var count = InputSize * InputSize * 3;
        var src = (float*)rgbFloat.Data;
        for (var i = 0; i < count; i++)
            dest[i] = src[i];
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _session.Dispose();
    }

    private sealed class PoseContext : IDisposable
    {
        public double Angle;
        public Point2f PadBias;
        public Point2f[] RotatedPalmBbox = [];
        public double R00, R01, R02, R10, R11, R12;

        public void Dispose() { }
    }
}

public sealed class HandPoseOutput
{
    public required HandLandmark[] Landmarks { get; init; }
    public required Rect2f BoundingBox { get; init; }
    public float Confidence { get; init; }
    public float HandednessScore { get; init; }
}
