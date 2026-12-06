using System.Runtime.InteropServices;
using CameraTune.Presets;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace CameraTune.Audio;

/// <summary>
/// Mic → pitch correction → monitor via NAudio WASAPI Shared (Fase 4).
/// Audio callbacks never touch the WPF Dispatcher.
/// <para>
/// <b>Bypass:</b> dry / effect off (SPEC F-A05) — voice still monitored without correction.
/// Strength follows <c>OpennessBus</c> × preset <c>strengthMax</c>; no hand → 0 → dry.
/// </para>
/// </summary>
public sealed class AudioPassthroughEngine : IDisposable
{
    /// <summary>Capture client buffer length (ms). Lower = less latency, more CPU.</summary>
    public const int DefaultCaptureBufferMs = 20;

    /// <summary>WasapiOut requested latency (ms) in Shared mode.</summary>
    public const int DefaultOutputLatencyMs = 40;

    private readonly object _gate = new();
    private readonly PitchCorrector _corrector = new();
    private WasapiCapture? _capture;
    private WasapiOut? _output;
    private BufferedWaveProvider? _ring;
    private MMDevice? _inputDevice;
    private MMDevice? _outputDevice;
    private bool _disposed;
    private int _bypass; // 0 = effect on, 1 = dry / effect off
    private string? _lastError;

    public AudioEngineStatus Status { get; private set; } = AudioEngineStatus.Idle;

    /// <summary>Buffer-based estimate: capture + output + DSP overhead (not chirp-measured).</summary>
    public int EstimatedLatencyMs { get; private set; }

    public int CaptureBufferMs { get; private set; } = DefaultCaptureBufferMs;
    public int OutputLatencyMs { get; private set; } = DefaultOutputLatencyMs;

    /// <summary>Extra ms attributed to SoundTouch pipeline when effect is active (honest badge).</summary>
    public const int EstimatedDspOverheadMs = 40;

    /// <summary>When true, open Shared Exclusive (device monopoly). Default false = Shared.</summary>
    public bool UseExclusiveMode { get; set; }

    public string? LastError => _lastError;

    public string? InputDeviceId { get; private set; }
    public string? OutputDeviceId { get; private set; }

    /// <summary>Bypass ON → dry voice (effect off). OFF → pitch correction follows hand.</summary>
    public bool Bypass
    {
        get => Volatile.Read(ref _bypass) != 0;
        set => Volatile.Write(ref _bypass, value ? 1 : 0);
    }

    public event EventHandler? StatusChanged;

    public static IReadOnlyList<AudioDeviceInfo> EnumerateInputDevices()
        => Enumerate(DataFlow.Capture);

    public static IReadOnlyList<AudioDeviceInfo> EnumerateOutputDevices()
        => Enumerate(DataFlow.Render);

    private static IReadOnlyList<AudioDeviceInfo> Enumerate(DataFlow flow)
    {
        var list = new List<AudioDeviceInfo>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultId = null;
            try
            {
                using var def = enumerator.GetDefaultAudioEndpoint(flow, Role.Communications);
                defaultId = def.ID;
            }
            catch
            {
                try
                {
                    using var def = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                    defaultId = def.ID;
                }
                catch
                {
                    // no default
                }
            }

            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                var id = device.ID;
                list.Add(new AudioDeviceInfo
                {
                    Id = id,
                    FriendlyName = device.FriendlyName,
                    IsDefault = defaultId is not null &&
                                string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)
                });
                device.Dispose();
            }
        }
        catch
        {
            // empty list → UI shows no-device state
        }

        return list
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.FriendlyName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Apply preset DSP params immediately (safe from UI thread).</summary>
    public void ApplyPreset(PresetParams parameters)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _corrector.ApplyPreset(parameters);
    }

    /// <summary>
    /// Start mic→DSP→monitor. Safe to call again after Stop (device change).
    /// </summary>
    public void Start(string? inputDeviceId, string? outputDeviceId,
        int captureBufferMs = DefaultCaptureBufferMs,
        int outputLatencyMs = DefaultOutputLatencyMs)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_gate)
        {
            StopLocked();

            CaptureBufferMs = Math.Clamp(captureBufferMs, 5, 200);
            OutputLatencyMs = Math.Clamp(outputLatencyMs, 10, 200);
            EstimatedLatencyMs = CaptureBufferMs + OutputLatencyMs + EstimatedDspOverheadMs;
            _lastError = null;

            SetStatus(AudioEngineStatus.Starting);

            try
            {
                using var enumerator = new MMDeviceEnumerator();

                _inputDevice = ResolveDevice(enumerator, DataFlow.Capture, inputDeviceId);
                if (_inputDevice is null)
                {
                    SetStatus(AudioEngineStatus.NoInputDevice);
                    return;
                }

                _outputDevice = ResolveDevice(enumerator, DataFlow.Render, outputDeviceId);
                if (_outputDevice is null)
                {
                    SetStatus(AudioEngineStatus.NoOutputDevice);
                    return;
                }

                InputDeviceId = _inputDevice.ID;
                OutputDeviceId = _outputDevice.ID;

                var shareMode = UseExclusiveMode
                    ? AudioClientShareMode.Exclusive
                    : AudioClientShareMode.Shared;

                _capture = new WasapiCapture(_inputDevice, useEventSync: true, CaptureBufferMs)
                {
                    ShareMode = shareMode
                };

                _corrector.Configure(_capture.WaveFormat);

                _ring = new BufferedWaveProvider(_capture.WaveFormat)
                {
                    DiscardOnBufferOverflow = true,
                    ReadFully = true,
                    BufferDuration = TimeSpan.FromMilliseconds(
                        Math.Max(160, CaptureBufferMs + OutputLatencyMs + EstimatedDspOverheadMs + 40))
                };

                _capture.DataAvailable += OnDataAvailable;
                _capture.RecordingStopped += OnRecordingStopped;

                _output = new WasapiOut(_outputDevice, shareMode, useEventSync: true, OutputLatencyMs);
                _output.Init(_ring);
                _output.PlaybackStopped += OnPlaybackStopped;

                _capture.StartRecording();
                _output.Play();

                SetStatus(Bypass ? AudioEngineStatus.Bypassed : AudioEngineStatus.Running);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                StopLocked();
                SetStatus(IsAccessDenied(ex) ? AudioEngineStatus.Denied : AudioEngineStatus.Error);
            }
        }
    }

    public void Stop()
    {
        if (_disposed)
            return;

        lock (_gate)
        {
            StopLocked();
            SetStatus(AudioEngineStatus.Idle);
        }
    }

    /// <summary>Refresh Running vs Bypassed without restarting devices.</summary>
    public void NotifyBypassChanged()
    {
        if (Status is AudioEngineStatus.Running or AudioEngineStatus.Bypassed)
            SetStatus(Bypass ? AudioEngineStatus.Bypassed : AudioEngineStatus.Running);
    }

    private void StopLocked()
    {
        if (_capture is not null)
        {
            _capture.DataAvailable -= OnDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            try
            {
                if (_capture.CaptureState != CaptureState.Stopped)
                    _capture.StopRecording();
            }
            catch
            {
                // ignore teardown races
            }

            _capture.Dispose();
            _capture = null;
        }

        if (_output is not null)
        {
            _output.PlaybackStopped -= OnPlaybackStopped;
            try
            {
                _output.Stop();
            }
            catch
            {
                // ignore
            }

            _output.Dispose();
            _output = null;
        }

        _ring = null;

        _inputDevice?.Dispose();
        _inputDevice = null;
        _outputDevice?.Dispose();
        _outputDevice = null;

        InputDeviceId = null;
        OutputDeviceId = null;
    }

    /// <summary>Hot path — no Dispatcher, no new allocations beyond ring AddSamples.</summary>
    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var ring = _ring;
        if (ring is null || e.BytesRecorded <= 0)
            return;

        try
        {
            _corrector.Process(e.Buffer, e.BytesRecorded, ring, Bypass);
        }
        catch
        {
            // Never let DSP exceptions kill the capture callback — fall back to dry.
            try
            {
                ring.AddSamples(e.Buffer, 0, e.BytesRecorded);
            }
            catch
            {
                // ignore
            }
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null)
            return;

        lock (_gate)
        {
            _lastError = e.Exception.Message;
            StopLocked();
            SetStatus(IsAccessDenied(e.Exception) ? AudioEngineStatus.Denied : AudioEngineStatus.Error);
        }
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null)
            return;

        lock (_gate)
        {
            _lastError = e.Exception.Message;
            StopLocked();
            SetStatus(AudioEngineStatus.Error);
        }
    }

    private static MMDevice? ResolveDevice(MMDeviceEnumerator enumerator, DataFlow flow, string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            try
            {
                return enumerator.GetDevice(id);
            }
            catch
            {
                // fall through to default
            }
        }

        try
        {
            return enumerator.GetDefaultAudioEndpoint(flow, Role.Communications);
        }
        catch
        {
            try
            {
                return enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            }
            catch
            {
                return null;
            }
        }
    }

    private static bool IsAccessDenied(Exception ex)
    {
        if (ex is UnauthorizedAccessException)
            return true;

        if (ex is COMException com)
        {
            const int E_ACCESSDENIED = unchecked((int)0x80070005);
            const int AUDCLNT_E_ENDPOINT_CREATE_FAILED = unchecked((int)0x8889000F);
            return com.HResult is E_ACCESSDENIED or AUDCLNT_E_ENDPOINT_CREATE_FAILED;
        }

        var msg = ex.Message;
        return msg.Contains("access", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("denied", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("privacy", StringComparison.OrdinalIgnoreCase);
    }

    private void SetStatus(AudioEngineStatus status)
    {
        if (Status == status)
            return;
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        lock (_gate)
        {
            StopLocked();
            Status = AudioEngineStatus.Idle;
        }

        _corrector.Dispose();
    }
}
