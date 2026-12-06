namespace CameraTune.Vision;

/// <summary>
/// Webcam device — WebView2/getUserMedia deviceId (primary) or OpenCV index (legacy).
/// </summary>
public sealed class CameraDeviceInfo
{
    public CameraDeviceInfo(int index, string displayName, string? deviceId = null)
    {
        Index = index;
        DisplayName = displayName;
        DeviceId = deviceId ?? string.Empty;
    }

    public int Index { get; }

    public string DisplayName { get; }

    /// <summary>Browser media device id (empty for legacy OpenCV-only entries).</summary>
    public string DeviceId { get; }

    public override string ToString() => DisplayName;
}
