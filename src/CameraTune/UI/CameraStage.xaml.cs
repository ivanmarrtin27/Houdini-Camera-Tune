using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CameraTune.Localization;
using CameraTune.Vision;
using Microsoft.Web.WebView2.Core;

namespace CameraTune.UI;

public partial class CameraStage : UserControl
{
    private const string VirtualHost = "cameratune.hands";

    private HandLandmarkEngine? _handEngine;
    private bool _suppressDeviceChange;
    private string? _lastDeviceId;
    private bool _webviewReady;
    private bool _mirror = true;
    private CameraStatus _status = CameraStatus.Idle;

    public CameraStage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        LocalizationManager.LanguageChanged += OnLanguageChanged;
    }

    public event EventHandler? HandEngineReady;
    public event EventHandler? DevicesChanged;
    public event EventHandler? SelectedDeviceChanged;

    public HandLandmarkEngine? HandEngine => _handEngine;

    /// <summary>Preferred camera deviceId from settings (applied when the device list arrives).</summary>
    public string? PreferredDeviceId { get; set; }

    public string? SelectedDeviceId =>
        (DeviceCombo.SelectedItem as CameraDeviceInfo)?.DeviceId ?? _lastDeviceId;

    public IReadOnlyList<CameraDeviceInfo> CurrentDevices =>
        DeviceCombo.ItemsSource as IReadOnlyList<CameraDeviceInfo>
        ?? Array.Empty<CameraDeviceInfo>();

    public void SetMirror(bool mirror)
    {
        _mirror = mirror;
        if (_webviewReady)
            PostCommand(new { cmd = "setMirror", mirror = _mirror });
    }

    public bool TrySelectDevice(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return false;

        PreferredDeviceId = deviceId;
        var list = CurrentDevices;
        var match = list.FirstOrDefault(d =>
            string.Equals(d.DeviceId, deviceId, StringComparison.Ordinal));
        if (match is null)
            return false;

        if (ReferenceEquals(DeviceCombo.SelectedItem, match))
            return true;

        _suppressDeviceChange = true;
        try
        {
            DeviceCombo.SelectedItem = match;
            _lastDeviceId = match.DeviceId;
        }
        finally
        {
            _suppressDeviceChange = false;
        }

        _ = StartSelectedDeviceAsync();
        SelectedDeviceChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ShowStarting();
        _handEngine = new HandLandmarkEngine();
        HandEngineReady?.Invoke(this, EventArgs.Empty);

        try
        {
            await InitializeWebViewAsync();
        }
        catch (Exception ex)
        {
            ApplyStatusUi(CameraStatus.Error, Loc("VisionModelErrorDetail") + "\n" + ex.Message);
        }
    }

    private async void OnUnloaded(object sender, RoutedEventArgs e)
    {
        LocalizationManager.LanguageChanged -= OnLanguageChanged;

        try
        {
            PostCommand(new { cmd = "stop" });
        }
        catch
        {
            /* ignore */
        }

        if (HandWebView.CoreWebView2 is not null)
        {
            HandWebView.CoreWebView2.WebMessageReceived -= OnWebMessageReceived;
            HandWebView.CoreWebView2.PermissionRequested -= OnPermissionRequested;
            HandWebView.CoreWebView2.ProcessFailed -= OnWebViewProcessFailed;
            HandWebView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
        }

        _handEngine?.Dispose();
        _handEngine = null;
        _webviewReady = false;

        await Task.CompletedTask;
    }

    private async Task InitializeWebViewAsync()
    {
        ApplyStatusUi(CameraStatus.Starting, Loc("VisionLoadingModelsDetail"));

        // Keep WebView2 profile off OneDrive / the bin folder — default UDF next to the
        // exe breaks media devices when the project lives under a synced Desktop path.
        var userDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CameraTune",
            "WebView2");
        Directory.CreateDirectory(userDataDir);

        var env = await CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, userDataFolder: userDataDir);
        await HandWebView.EnsureCoreWebView2Async(env);

        var core = HandWebView.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 CoreWebView2 is null.");

        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsZoomControlEnabled = false;

        // Avoid duplicate handlers if Retry re-inits before "ready".
        core.PermissionRequested -= OnPermissionRequested;
        core.WebMessageReceived -= OnWebMessageReceived;
        core.ProcessFailed -= OnWebViewProcessFailed;
        core.NavigationCompleted -= OnNavigationCompleted;
        core.PermissionRequested += OnPermissionRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.ProcessFailed += OnWebViewProcessFailed;
        core.NavigationCompleted += OnNavigationCompleted;

        var assetsDir = ResolveHandTrackingAssetsDir();
        // Fail fast if landmark models were never vendored (common after incomplete vendor-hands).
        var landmark = Path.Combine(assetsDir, "vendor", "hands", "hand_landmark_full.tflite");
        if (!File.Exists(landmark))
        {
            throw new FileNotFoundException(
                "MediaPipe landmark model missing. Run scripts/vendor-hands.ps1, then rebuild.",
                landmark);
        }

        core.SetVirtualHostNameToFolderMapping(
            VirtualHost,
            assetsDir,
            CoreWebView2HostResourceAccessKind.Allow);

        _webviewReady = false;
        core.Navigate($"https://{VirtualHost}/index.html");
    }

    private void OnWebViewProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        ApplyStatusUi(
            CameraStatus.Error,
            Loc("VisionModelErrorDetail") + $"\nWebView2: {e.ProcessFailedKind}");
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
            return;

        ApplyStatusUi(
            CameraStatus.Error,
            Loc("VisionModelErrorDetail") +
            $"\nNavigation failed ({e.WebErrorStatus}). Check Assets/HandTracking under the app folder.");
    }

    private static string ResolveHandTrackingAssetsDir()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Assets", "HandTracking");
        if (Directory.Exists(dir) && File.Exists(Path.Combine(dir, "index.html")))
            return dir;

        throw new DirectoryNotFoundException(
            "Hand tracking assets missing. Expected Assets/HandTracking/index.html next to the app.");
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (e.PermissionKind is CoreWebView2PermissionKind.Camera
            or CoreWebView2PermissionKind.Microphone
            or CoreWebView2PermissionKind.Autoplay)
        {
            e.State = CoreWebView2PermissionState.Allow;
            e.Handled = true;
            try { e.SavesInProfile = true; }
            catch { /* older runtimes */ }
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? json = null;
        try
        {
            // Prefer raw string when bridge posts JSON.stringify(...) — avoids double-encoding pitfalls.
            json = e.TryGetWebMessageAsString();
        }
        catch
        {
            /* fall through */
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            try { json = e.WebMessageAsJson; }
            catch { return; }
        }

        if (string.IsNullOrWhiteSpace(json))
            return;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            // postMessage(JSON.stringify(obj)) → string; WebMessageAsJson wraps it as a JSON string value.
            if (root.ValueKind == JsonValueKind.String)
            {
                var inner = root.GetString();
                if (string.IsNullOrWhiteSpace(inner))
                    return;
                using var innerDoc = JsonDocument.Parse(inner);
                HandleHostMessage(innerDoc.RootElement);
                return;
            }

            HandleHostMessage(root);
        }
        catch
        {
            // Never let a malformed hand frame tear down the WebView2 message pump.
        }
    }

    private void HandleHostMessage(JsonElement root)
    {
        if (!root.TryGetProperty("type", out var typeEl))
            return;

        var type = typeEl.GetString();
        switch (type)
        {
            case "ready":
                _webviewReady = true;
                PostCommand(new { cmd = "setMirror", mirror = _mirror });
                PostCommand(new { cmd = "listDevices" });
                break;

            case "devices":
                ApplyDeviceList(root);
                break;

            case "status":
                ApplyBridgeStatus(root);
                break;

            case "hand":
                ApplyHandMessage(root);
                break;
        }
    }

    private void ApplyDeviceList(JsonElement root)
    {
        if (!root.TryGetProperty("devices", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return;

        var list = new List<CameraDeviceInfo>();
        var i = 0;
        foreach (var d in arr.EnumerateArray())
        {
            var id = d.TryGetProperty("deviceId", out var idEl) ? idEl.GetString() ?? "" : "";
            var label = d.TryGetProperty("label", out var labEl) ? labEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(label))
                label = $"Camera {i}";
            list.Add(new CameraDeviceInfo(i, label!, id));
            i++;
        }

        _suppressDeviceChange = true;
        try
        {
            DeviceCombo.ItemsSource = list;
            if (list.Count == 0)
            {
                DeviceCombo.SelectedIndex = -1;
                ApplyStatusUi(CameraStatus.NoDevice);
                DevicesChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            var preferred =
                list.FirstOrDefault(d =>
                    !string.IsNullOrEmpty(PreferredDeviceId) &&
                    string.Equals(d.DeviceId, PreferredDeviceId, StringComparison.Ordinal))
                ?? list.FirstOrDefault(d =>
                    !string.IsNullOrEmpty(_lastDeviceId) &&
                    string.Equals(d.DeviceId, _lastDeviceId, StringComparison.Ordinal))
                ?? list[0];

            DeviceCombo.SelectedItem = preferred;
            _lastDeviceId = preferred.DeviceId;
            PreferredDeviceId = preferred.DeviceId;
        }
        finally
        {
            _suppressDeviceChange = false;
        }

        DevicesChanged?.Invoke(this, EventArgs.Empty);
        SelectedDeviceChanged?.Invoke(this, EventArgs.Empty);
        _ = StartSelectedDeviceAsync();
    }

    private void ApplyBridgeStatus(JsonElement root)
    {
        var status = root.TryGetProperty("status", out var s) ? s.GetString() : null;
        var detail = root.TryGetProperty("detail", out var d) ? d.GetString() : null;

        switch (status)
        {
            case "running":
                ApplyStatusUi(CameraStatus.Running);
                break;
            case "starting":
                ApplyStatusUi(CameraStatus.Starting);
                break;
            case "denied":
                ApplyStatusUi(CameraStatus.AccessDenied, detail);
                break;
            case "error":
                ApplyStatusUi(CameraStatus.Error, detail);
                break;
            case "idle":
                ApplyStatusUi(CameraStatus.Idle);
                break;
        }
    }

    private void ApplyHandMessage(JsonElement root)
    {
        if (_handEngine is null)
            return;

        if (!ReadPresent(root))
        {
            _handEngine.ApplyLost();
            return;
        }

        if (!root.TryGetProperty("landmarks", out var lmArr) || lmArr.ValueKind != JsonValueKind.Array)
        {
            _handEngine.ApplyLost();
            return;
        }

        var landmarks = new HandLandmark[HandLandmarkIds.Count];
        var count = 0;
        foreach (var pt in lmArr.EnumerateArray())
        {
            if (count >= HandLandmarkIds.Count)
                break;

            if (!TryReadLandmark(pt, out var lm))
                continue;

            landmarks[count++] = lm;
        }

        if (count < HandLandmarkIds.Count)
        {
            _handEngine.ApplyLost();
            return;
        }

        var width = ReadInt(root, "width", 1280);
        var height = ReadInt(root, "height", 720);
        var score = ReadFloat(root, "score", 0.9f);
        var fps = root.TryGetProperty("fps", out var f) && f.ValueKind == JsonValueKind.Number
            ? f.GetDouble()
            : (double?)null;
        var handednessLabel = root.TryGetProperty("handedness", out var hl) ? hl.GetString() : "Right";
        // MediaPipe: "Right" / "Left" — map to score used by HandDetectionResult
        var handednessScore = string.Equals(handednessLabel, "Left", StringComparison.OrdinalIgnoreCase)
            ? 0.05f
            : 0.95f;

        _handEngine.ApplyLandmarks(landmarks, score, handednessScore, width, height, fps);
    }

    private static bool ReadPresent(JsonElement root)
    {
        if (!root.TryGetProperty("present", out var p))
            return false;

        return p.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => p.TryGetInt32(out var n) ? n != 0 : p.GetDouble() != 0,
            JsonValueKind.String => bool.TryParse(p.GetString(), out var b) && b,
            _ => false
        };
    }

    private static bool TryReadLandmark(JsonElement pt, out HandLandmark landmark)
    {
        // Preferred: [x, y, z]
        if (pt.ValueKind == JsonValueKind.Array && pt.GetArrayLength() >= 2)
        {
            landmark = new HandLandmark(
                ReadNumber(pt[0]),
                ReadNumber(pt[1]),
                pt.GetArrayLength() > 2 ? ReadNumber(pt[2]) : 0f);
            return true;
        }

        // Fallback: { x, y, z } (MediaPipe NormalizedLandmark shape)
        if (pt.ValueKind == JsonValueKind.Object
            && pt.TryGetProperty("x", out var xEl)
            && pt.TryGetProperty("y", out var yEl))
        {
            var z = pt.TryGetProperty("z", out var zEl) ? ReadNumber(zEl) : 0f;
            landmark = new HandLandmark(ReadNumber(xEl), ReadNumber(yEl), z);
            return true;
        }

        landmark = default;
        return false;
    }

    private static float ReadNumber(JsonElement el)
        => el.ValueKind == JsonValueKind.Number ? el.GetSingle() : 0f;

    private static int ReadInt(JsonElement root, string name, int fallback)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.Number)
            return fallback;
        if (el.TryGetInt32(out var i))
            return i;
        return (int)Math.Round(el.GetDouble());
    }

    private static float ReadFloat(JsonElement root, string name, float fallback)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.Number)
            return fallback;
        return el.GetSingle();
    }

    private async Task StartSelectedDeviceAsync()
    {
        if (!_webviewReady || HandWebView.CoreWebView2 is null)
            return;

        if (DeviceCombo.SelectedItem is not CameraDeviceInfo device)
        {
            ApplyStatusUi(CameraStatus.NoDevice);
            return;
        }

        _lastDeviceId = device.DeviceId;
        ShowStarting();
        PostCommand(new { cmd = "setMirror", mirror = _mirror });
        PostCommand(new { cmd = "start", deviceId = device.DeviceId });
        await Task.CompletedTask;
    }

    private async void DeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressDeviceChange || !IsLoaded)
            return;

        if (DeviceCombo.SelectedItem is CameraDeviceInfo device)
        {
            _lastDeviceId = device.DeviceId;
            PreferredDeviceId = device.DeviceId;
            SelectedDeviceChanged?.Invoke(this, EventArgs.Empty);
        }

        await StartSelectedDeviceAsync();
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (!_webviewReady)
        {
            try
            {
                await InitializeWebViewAsync();
            }
            catch (Exception ex)
            {
                ApplyStatusUi(CameraStatus.Error, ex.Message);
            }
            return;
        }

        PostCommand(new { cmd = "listDevices" });
    }

    private void PostCommand(object payload)
    {
        if (HandWebView.CoreWebView2 is null)
            return;

        var json = JsonSerializer.Serialize(payload);
        HandWebView.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void ShowStarting()
    {
        ApplyStatusUi(CameraStatus.Starting);
    }

    private void ApplyStatusUi(CameraStatus status, string? detail = null)
    {
        _status = status;
        var running = status == CameraStatus.Running;
        StatusOverlay.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        StatusOverlay.IsHitTestVisible = !running;
        RetryButton.Visibility = running || status == CameraStatus.Starting
            ? Visibility.Collapsed
            : Visibility.Visible;

        StatusTitle.Foreground = status is CameraStatus.AccessDenied or CameraStatus.Error or CameraStatus.NoDevice
            ? (Brush)FindResource("Danger")
            : (Brush)FindResource("TextPrimary");

        StatusTitle.Text = status switch
        {
            CameraStatus.Starting => Loc("CameraStarting"),
            CameraStatus.NoDevice => Loc("CameraNoDeviceTitle"),
            CameraStatus.AccessDenied => Loc("CameraDeniedTitle"),
            CameraStatus.Error => Loc("CameraErrorTitle"),
            CameraStatus.Idle => Loc("CameraTitle"),
            _ => Loc("CameraTitle")
        };

        var baseMsg = status switch
        {
            CameraStatus.Starting => Loc("CameraStartingDetail"),
            CameraStatus.NoDevice => Loc("CameraNoDeviceDetail"),
            CameraStatus.AccessDenied => Loc("CameraDeniedDetail"),
            CameraStatus.Error => Loc("CameraErrorDetail"),
            CameraStatus.Idle => Loc("CameraPlaceholder"),
            _ => Loc("CameraPlaceholder")
        };

        StatusMessage.Text = string.IsNullOrWhiteSpace(detail) ? baseMsg : baseMsg + "\n" + detail;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        ApplyStatusUi(_status);
    }

    private static string Loc(string key)
    {
        try
        {
            return Application.Current.TryFindResource(key) as string ?? key;
        }
        catch
        {
            return key;
        }
    }
}
