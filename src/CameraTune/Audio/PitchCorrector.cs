using System.Runtime.InteropServices;
using CameraTune.Presets;
using CameraTune.Vision;
using NAudio.Wave;
using NWaves.Features;
using SoundTouch;

namespace CameraTune.Audio;

/// <summary>
/// Realtime pitch-correction DSP for the NAudio capture callback.
/// <para>
/// Approach (Spike C): <b>NWaves YIN</b> detects F0; snap to chromatic/scale;
/// <b>SoundTouch.Net</b> (pure managed, LGPL) shifts by smoothed semitone correction.
/// Strength = openness × strengthMax. Bypass / strength≈0 → dry passthrough (no SoundTouch latency).
/// </para>
/// Tradeoffs: not commercial Autotune quality; monophonic voice assumed; metallic artifacts on hard presets.
/// </summary>
public sealed class PitchCorrector : IDisposable
{
    private const float MinHz = 70f;
    private const float MaxHz = 900f;
    private const float SilenceRms = 0.008f;
    private const float StrengthEpsilon = 0.02f;

    private readonly object _paramGate = new();
    private readonly SoundTouchProcessor _touch = new();

    private WaveFormat? _format;
    private int _channels;
    private int _sampleRate;
    private bool _ieeeFloat;
    private bool _pcm16;
    private int _bytesPerFrame;

    // Analysis ring (mono)
    private float[] _analysis = Array.Empty<float>();
    private int _analysisWrite;
    private int _analysisCount;
    private int _analysisFrame;
    private int _samplesSinceDetect;

    // Work buffers (preallocated on Configure)
    private float[] _interleavedIn = Array.Empty<float>();
    private float[] _interleavedOut = Array.Empty<float>();
    private float[] _monoScratch = Array.Empty<float>();
    private float[] _touchOut = Array.Empty<float>();
    private byte[] _byteOut = Array.Empty<byte>();

    // Smoothed control state (audio thread)
    private float _smoothStrength;
    private float _smoothSemis;
    private float _detectedHz;
    private bool _touchPrimed;
    private float _lastOpenness;

    // Snapshot of preset params (copied under lock)
    private float _strengthMax = 0.5f;
    private float _retuneSpeedMs = 60f;
    private float _dryWet = 0.8f;
    private float _transpose;
    private SnapTarget _snap = SnapTarget.Chromatic;

    /// <summary>Last openness read from <see cref="OpennessBus"/> (audio thread).</summary>
    public float LastOpenness => Volatile.Read(ref _lastOpenness);

    /// <summary>Smoothed effect strength after openness × strengthMax.</summary>
    public float LastStrength => _smoothStrength;

    public void Configure(WaveFormat format)
    {
        _format = format;
        _channels = Math.Max(1, format.Channels);
        _sampleRate = format.SampleRate;
        _ieeeFloat = format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32;
        _pcm16 = format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16;
        _bytesPerFrame = format.BlockAlign;

        // ~48 ms analysis window (enough for YIN down to ~70 Hz)
        _analysisFrame = Math.Clamp(_sampleRate / 20, 1024, 4096);
        _analysis = new float[_analysisFrame * 2];
        _analysisWrite = 0;
        _analysisCount = 0;
        _samplesSinceDetect = _analysisFrame;

        // Capacity for a large WASAPI chunk (~100 ms)
        var maxFrames = Math.Max(_sampleRate / 5, 4096);
        _interleavedIn = new float[maxFrames * _channels];
        _interleavedOut = new float[maxFrames * _channels];
        _monoScratch = new float[maxFrames];
        _touchOut = new float[maxFrames * _channels + 4096];
        _byteOut = new byte[maxFrames * _bytesPerFrame + 4096];

        _touch.Clear();
        _touch.Channels = _channels;
        _touch.SampleRate = _sampleRate;
        _touch.Tempo = 1.0;
        _touch.Rate = 1.0;
        _touch.PitchSemiTones = 0;
        // Lower sequence = less latency, slightly worse quality — prefer demo latency.
        _touch.SetSetting(SettingId.UseQuickSeek, 1);
        _touch.SetSetting(SettingId.SequenceDurationMs, 35);
        _touch.SetSetting(SettingId.SeekWindowDurationMs, 12);
        _touch.SetSetting(SettingId.OverlapDurationMs, 6);
        _touchPrimed = false;
        _smoothStrength = 0;
        _smoothSemis = 0;
        _detectedHz = 0;
    }

    public void ApplyPreset(PresetParams parameters)
    {
        lock (_paramGate)
        {
            _strengthMax = Math.Clamp(parameters.StrengthMax, 0f, 1f);
            _retuneSpeedMs = Math.Clamp(parameters.RetuneSpeedMs, 1f, 500f);
            _dryWet = Math.Clamp(parameters.DryWet, 0f, 1f);
            _transpose = Math.Clamp(parameters.Transpose, -12f, 12f);
            _snap = parameters.SnapMode == SnapMode.Scale
                ? SnapTarget.FromKeyScale(parameters.Key, parameters.Scale)
                : SnapTarget.Chromatic;
        }
    }

    /// <summary>
    /// Process a capture buffer into <paramref name="destination"/> (ring).
    /// When <paramref name="bypass"/> or strength≈0, writes dry audio.
    /// </summary>
    public void Process(byte[] buffer, int bytesRecorded, BufferedWaveProvider destination, bool bypass)
    {
        if (_format is null || bytesRecorded <= 0 || _bytesPerFrame <= 0)
            return;

        if (!_ieeeFloat && !_pcm16)
        {
            // Unsupported encoding — dry passthrough.
            destination.AddSamples(buffer, 0, bytesRecorded);
            return;
        }

        var frames = bytesRecorded / _bytesPerFrame;
        if (frames <= 0)
            return;

        EnsureCapacity(frames);

        DecodeToFloat(buffer, bytesRecorded, frames);

        // Always feed analysis (even when bypassed) so detect stays warm.
        PushAnalysis(frames);

        float strengthMax, retuneMs, dryWet, transpose;
        SnapTarget snap;
        lock (_paramGate)
        {
            strengthMax = _strengthMax;
            retuneMs = _retuneSpeedMs;
            dryWet = _dryWet;
            transpose = _transpose;
            snap = _snap;
        }

        // Read the vision bus every capture buffer — this is the hand→autotune cable.
        var openness = OpennessBus.Current;
        Volatile.Write(ref _lastOpenness, openness);
        var targetStrength = bypass ? 0f : Math.Clamp(openness * strengthMax, 0f, 1f);

        // Smooth strength (~70 ms) so hand open/close isn't clicky.
        var strengthAlpha = ExpAlpha(70f, frames);
        _smoothStrength += (targetStrength - _smoothStrength) * strengthAlpha;

        if (bypass || _smoothStrength < StrengthEpsilon)
        {
            // Dry path: effect off / no hand — never mute the monitor.
            if (_touchPrimed)
            {
                _touch.Clear();
                _touchPrimed = false;
                _smoothSemis = 0;
            }

            EncodeToBytes(frames, _interleavedIn);
            destination.AddSamples(_byteOut, 0, frames * _bytesPerFrame);
            return;
        }

        // Pitch detect periodically
        _samplesSinceDetect += frames;
        if (_samplesSinceDetect >= _analysisFrame / 2)
        {
            _samplesSinceDetect = 0;
            UpdatePitchDetect();
        }

        var targetSemis = 0f;
        if (_detectedHz >= MinHz)
        {
            var snapped = PitchSnap.SnapHz(_detectedHz, snap);
            if (snapped > 1f && _detectedHz > 1f)
            {
                var correction = 12f * MathF.Log2(snapped / _detectedHz);
                targetSemis = correction * _smoothStrength + transpose * _smoothStrength;
            }
            else
            {
                targetSemis = transpose * _smoothStrength;
            }

            // Already on a scale note → snap≈0 and open-hand can sound "dry".
            // Nudge a bit so Pop Hard / T-Pain stay audibly engaged while strength is high.
            if (MathF.Abs(targetSemis) < 0.08f && _smoothStrength > 0.55f)
                targetSemis = (_smoothStrength - 0.55f) * 1.4f;
        }
        else
        {
            // Weak / missing F0 (speech, noise): still apply a light stepped pull so
            // open hand ≠ silent dry. Bypass / fist stay on the true dry path above.
            targetSemis = transpose * _smoothStrength;
            if (_smoothStrength > 0.45f)
                targetSemis += (_smoothStrength - 0.45f) * 2.0f;
        }

        // Retune speed: how fast we approach the target correction.
        var retuneAlpha = ExpAlpha(retuneMs, frames);
        _smoothSemis += (targetSemis - _smoothSemis) * retuneAlpha;

        _touch.PitchSemiTones = _smoothSemis;
        _touch.PutSamples(_interleavedIn.AsSpan(0, frames * _channels), frames);
        _touchPrimed = true;

        var available = _touch.AvailableSamples;
        var received = 0;
        if (available > 0)
        {
            var toRead = Math.Min(available, _touchOut.Length / _channels);
            received = _touch.ReceiveSamples(_touchOut.AsSpan(0, toRead * _channels), toRead);
        }

        // Mix dry/wet (dryWet is independent of strength; strength only scales pitch snap).
        // If SoundTouch is still filling its pipeline, fall back to dry for missing frames.
        // Never collapse to silence if wet is empty/near-zero (Bypass/open-hand must stay audible).
        var wetAmount = dryWet;
        var dryAmount = 1f - wetAmount;

        if (received <= 0)
        {
            EncodeToBytes(frames, _interleavedIn);
            destination.AddSamples(_byteOut, 0, frames * _bytesPerFrame);
            return;
        }

        var outFrames = Math.Min(frames, received);
        double wetEnergy = 0;
        var wetSamples = outFrames * _channels;
        for (var i = 0; i < wetSamples; i++)
        {
            var w = _touchOut[i];
            wetEnergy += w * w;
        }

        var wetRms = wetSamples > 0 ? Math.Sqrt(wetEnergy / wetSamples) : 0;
        if (wetRms < SilenceRms * 0.5)
        {
            // SoundTouch produced near-silence — keep dry monitor alive.
            EncodeToBytes(frames, _interleavedIn);
            destination.AddSamples(_byteOut, 0, frames * _bytesPerFrame);
            return;
        }

        for (var i = 0; i < wetSamples; i++)
        {
            var dry = i < _interleavedIn.Length ? _interleavedIn[i] : 0f;
            var wet = _touchOut[i];
            _interleavedOut[i] = dry * dryAmount + wet * wetAmount;
        }

        // If SoundTouch returned fewer frames than input, pad with dry tail.
        for (var i = wetSamples; i < frames * _channels; i++)
            _interleavedOut[i] = _interleavedIn[i];

        EncodeToBytes(frames, _interleavedOut);
        destination.AddSamples(_byteOut, 0, frames * _bytesPerFrame);
    }

    private void UpdatePitchDetect()
    {
        if (_analysisCount < _analysisFrame)
            return;

        // Copy last analysisFrame samples into contiguous monoScratch.
        var start = _analysisWrite - _analysisFrame;
        if (start < 0)
            start += _analysis.Length;

        for (var i = 0; i < _analysisFrame; i++)
        {
            var idx = start + i;
            if (idx >= _analysis.Length)
                idx -= _analysis.Length;
            _monoScratch[i] = _analysis[idx];
        }

        // Simple RMS gate — skip YIN on silence.
        double acc = 0;
        for (var i = 0; i < _analysisFrame; i++)
        {
            var s = _monoScratch[i];
            acc += s * s;
        }

        var rms = Math.Sqrt(acc / _analysisFrame);
        if (rms < SilenceRms)
        {
            _detectedHz = 0;
            return;
        }

        try
        {
            var hz = Pitch.FromYin(_monoScratch, _sampleRate, 0, _analysisFrame, MinHz, MaxHz, 0.15f);
            _detectedHz = hz is > MinHz and < MaxHz ? hz : 0f;
        }
        catch
        {
            // YIN can throw on short/ill-conditioned frames — keep previous.
        }
    }

    private void PushAnalysis(int frames)
    {
        // Downmix first channel-weighted average into analysis ring.
        for (var f = 0; f < frames; f++)
        {
            float sample = 0;
            var baseIdx = f * _channels;
            for (var c = 0; c < _channels; c++)
                sample += _interleavedIn[baseIdx + c];
            sample /= _channels;

            _analysis[_analysisWrite] = sample;
            _analysisWrite++;
            if (_analysisWrite >= _analysis.Length)
                _analysisWrite = 0;
            if (_analysisCount < _analysis.Length)
                _analysisCount++;
        }
    }

    private void DecodeToFloat(byte[] buffer, int bytesRecorded, int frames)
    {
        if (_ieeeFloat)
        {
            var floatCount = frames * _channels;
            var byteLen = floatCount * sizeof(float);
            MemoryMarshal.Cast<byte, float>(buffer.AsSpan(0, byteLen))
                .CopyTo(_interleavedIn.AsSpan(0, floatCount));
            return;
        }

        // PCM 16-bit little-endian
        var src = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, frames * _channels * sizeof(short)));
        for (var i = 0; i < src.Length; i++)
            _interleavedIn[i] = src[i] / 32768f;
    }

    private void EncodeToBytes(int frames, float[] interleaved)
    {
        if (_ieeeFloat)
        {
            var floatCount = frames * _channels;
            MemoryMarshal.Cast<float, byte>(interleaved.AsSpan(0, floatCount))
                .CopyTo(_byteOut.AsSpan(0, floatCount * sizeof(float)));
            return;
        }

        var dst = MemoryMarshal.Cast<byte, short>(_byteOut.AsSpan(0, frames * _channels * sizeof(short)));
        for (var i = 0; i < frames * _channels; i++)
        {
            var s = interleaved[i];
            if (s > 1f) s = 1f;
            else if (s < -1f) s = -1f;
            dst[i] = (short)(s * 32767f);
        }
    }

    private void EnsureCapacity(int frames)
    {
        var needed = frames * _channels;
        if (_interleavedIn.Length >= needed)
            return;

        _interleavedIn = new float[needed];
        _interleavedOut = new float[needed];
        _monoScratch = new float[Math.Max(frames, _analysisFrame)];
        _touchOut = new float[needed + 4096];
        _byteOut = new byte[frames * _bytesPerFrame + 4096];
    }

    /// <summary>One-pole coefficient for a time-constant over <paramref name="frames"/> samples.</summary>
    private float ExpAlpha(float timeConstantMs, int frames)
    {
        if (timeConstantMs <= 1f || _sampleRate <= 0)
            return 1f;
        var dt = frames / (float)_sampleRate;
        var tc = timeConstantMs / 1000f;
        return 1f - MathF.Exp(-dt / tc);
    }

    public void Dispose()
    {
        _touch.Clear();
    }
}
