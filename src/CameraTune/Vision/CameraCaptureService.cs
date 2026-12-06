using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OpenCvSharp;
using OpenCvSharp.WpfExtensions;

namespace CameraTune.Vision;

public enum CameraStatus
{
    Idle,
    Starting,
    Running,
    NoDevice,
    AccessDenied,
    Error
}

/// <summary>
/// Legacy OpenCvSharp webcam capture (preview only).
/// Primary hand tracking is WebView2 + MediaPipe Hands in <c>CameraStage</c>.
/// </summary>
public sealed class CameraCaptureService : IDisposable
{
    private const int MaxProbeIndex = 8;
    private const int TargetWidth = 1280;
    private const int TargetHeight = 720;

    private readonly Dispatcher _dispatcher;
    private readonly object _sync = new();

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private WriteableBitmap? _bitmap;
    private HandDetectionResult? _latestHand;
    private int _deviceIndex;
    private bool _mirror = true;
    private bool _disposed;
    private int _framePending;

    public CameraCaptureService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public CameraStatus Status { get; private set; } = CameraStatus.Idle;

    public string? StatusDetail { get; private set; }

    public int CurrentDeviceIndex => _deviceIndex;

    public bool Mirror
    {
        get => _mirror;
        set => _mirror = value;
    }

    public WriteableBitmap? CurrentBitmap => _bitmap;

    public HandDetectionResult? LatestHand
    {
        get
        {
            lock (_sync) return _latestHand;
        }
    }

    public event EventHandler? StatusChanged;
    public event EventHandler? FrameReady;
    public event EventHandler? HandUpdated;

    public static IReadOnlyList<CameraDeviceInfo> EnumerateDevices()
    {
        var list = new List<CameraDeviceInfo>();

        for (var i = 0; i <= MaxProbeIndex; i++)
        {
            try
            {
                using var cap = new VideoCapture(i, VideoCaptureAPIs.DSHOW);
                if (!cap.IsOpened())
                {
                    cap.Open(i, VideoCaptureAPIs.MSMF);
                }

                if (!cap.IsOpened())
                    continue;

                using var probe = new Mat();
                if (!cap.Read(probe) || probe.Empty())
                {
                    cap.Release();
                    continue;
                }

                list.Add(new CameraDeviceInfo(i, $"Camera {i}"));
                cap.Release();
            }
            catch
            {
                // Skip unreadable indices
            }
        }

        return list;
    }

    public async Task StartAsync(int deviceIndex = 0, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await StopAsync().ConfigureAwait(false);

        _deviceIndex = deviceIndex;
        SetStatus(CameraStatus.Starting, null);

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _cts.Token;
        _loopTask = Task.Run(() => CaptureLoop(deviceIndex, token), token);

        await Task.Delay(150, CancellationToken.None).ConfigureAwait(false);
    }

    public async Task StopAsync()
    {
        var cts = _cts;
        var task = _loopTask;
        _cts = null;
        _loopTask = null;

        if (cts is not null)
        {
            try { cts.Cancel(); } catch { /* ignore */ }
        }

        if (task is not null)
        {
            try { await task.ConfigureAwait(false); }
            catch (OperationCanceledException) { /* expected */ }
            catch { /* swallow shutdown errors */ }
        }

        cts?.Dispose();

        await _dispatcher.InvokeAsync(() =>
        {
            _bitmap = null;
            lock (_sync) _latestHand = null;
        });

        OpennessBus.Publish(0f);

        if (Status is CameraStatus.Running or CameraStatus.Starting)
            SetStatus(CameraStatus.Idle, null);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        try
        {
            StopAsync().GetAwaiter().GetResult();
        }
        catch
        {
            // best-effort dispose
        }
    }

    private void CaptureLoop(int deviceIndex, CancellationToken token)
    {
        VideoCapture? capture = null;
        Mat? frame = null;
        Mat? flipped = null;

        try
        {
            capture = OpenCapture(deviceIndex);
            if (capture is null || !capture.IsOpened())
            {
                SetStatus(CameraStatus.NoDevice, "open-failed");
                return;
            }

            capture.Set(VideoCaptureProperties.FrameWidth, TargetWidth);
            capture.Set(VideoCaptureProperties.FrameHeight, TargetHeight);

            frame = new Mat();
            flipped = new Mat();

            if (!capture.Read(frame) || frame.Empty())
            {
                SetStatus(CameraStatus.AccessDenied, "read-failed");
                return;
            }

            SetStatus(CameraStatus.Running, null);

            while (!token.IsCancellationRequested)
            {
                if (!capture.Read(frame) || frame.Empty())
                {
                    SetStatus(CameraStatus.Error, "frame-lost");
                    break;
                }

                Mat display = frame;
                if (_mirror)
                {
                    Cv2.Flip(frame, flipped, FlipMode.Y);
                    display = flipped;
                }

                // Hand tracking lives in WebView2; this loop is preview-only.
                PublishFrame(display, hand: null);
            }
        }
        catch (OperationCanceledException)
        {
            // normal stop
        }
        catch (Exception ex)
        {
            var denied = LooksLikeAccessDenied(ex);
            SetStatus(denied ? CameraStatus.AccessDenied : CameraStatus.Error, ex.Message);
        }
        finally
        {
            flipped?.Dispose();
            frame?.Dispose();
            capture?.Release();
            capture?.Dispose();
        }
    }

    private static VideoCapture? OpenCapture(int deviceIndex)
    {
        var cap = new VideoCapture(deviceIndex, VideoCaptureAPIs.DSHOW);
        if (cap.IsOpened())
            return cap;

        cap.Dispose();
        cap = new VideoCapture(deviceIndex, VideoCaptureAPIs.MSMF);
        return cap.IsOpened() ? cap : null;
    }

    private void PublishFrame(Mat display, HandDetectionResult? hand)
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
            return;

        if (Interlocked.CompareExchange(ref _framePending, 1, 0) != 0)
            return;

        Mat copy;
        try
        {
            copy = display.Clone();
        }
        catch
        {
            Interlocked.Exchange(ref _framePending, 0);
            return;
        }

        try
        {
            _dispatcher.BeginInvoke(() =>
            {
                try
                {
                    if (_disposed || Status != CameraStatus.Running)
                        return;

                    if (_bitmap is null
                        || _bitmap.PixelWidth != copy.Width
                        || _bitmap.PixelHeight != copy.Height)
                    {
                        _bitmap = copy.ToWriteableBitmap();
                    }
                    else
                    {
                        WriteableBitmapConverter.ToWriteableBitmap(copy, _bitmap);
                    }

                    lock (_sync)
                        _latestHand = hand;

                    FrameReady?.Invoke(this, EventArgs.Empty);
                    HandUpdated?.Invoke(this, EventArgs.Empty);
                }
                finally
                {
                    copy.Dispose();
                    Interlocked.Exchange(ref _framePending, 0);
                }
            }, DispatcherPriority.Render);
        }
        catch
        {
            copy.Dispose();
            Interlocked.Exchange(ref _framePending, 0);
        }
    }

    private void SetStatus(CameraStatus status, string? detail)
    {
        lock (_sync)
        {
            Status = status;
            StatusDetail = detail;
        }

        if (_dispatcher.CheckAccess())
        {
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
        else if (!_dispatcher.HasShutdownStarted)
        {
            try
            {
                _dispatcher.BeginInvoke(() => StatusChanged?.Invoke(this, EventArgs.Empty));
            }
            catch
            {
                // ignore
            }
        }
    }

    private static bool LooksLikeAccessDenied(Exception ex)
    {
        var msg = ex.Message ?? string.Empty;
        return msg.Contains("access", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("denied", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("permission", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("autoriz", StringComparison.OrdinalIgnoreCase);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
