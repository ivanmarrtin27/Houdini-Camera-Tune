using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CameraTune.Audio;
using CameraTune.Localization;
using CameraTune.Presets;

namespace CameraTune.UI;

public partial class ControlPanel : UserControl
{
    public const double ExpandedBodyWidth = 252;
    private const double AnimationMs = 260;

    private bool _collapsed;
    private bool _animating;
    private float _targetIntensity;
    private float _displayedIntensity;
    private AudioPassthroughEngine? _audio;
    private PresetCatalog? _presets;
    private bool _suppressAudioDeviceChange;
    private readonly ObservableCollection<PresetListItem> _presetItems = new();
    private System.Windows.Threading.DispatcherTimer? _meterTimer;

    public ControlPanel()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += (_, _) => ApplyIntensityVisual(_displayedIntensity);
        LocalizationManager.LanguageChanged += OnLanguageChanged;
        PresetList.ItemsSource = _presetItems;
    }

    public event EventHandler? CollapseChanged;
    public event EventHandler? CalibrateRequested;
    public event EventHandler? AudioDevicesChanged;
    public event EventHandler? PresetChanged;
    public event EventHandler? EditPresetsRequested;

    public bool IsCollapsed => _collapsed;

    public bool IsBypassEnabled => BypassToggle.IsChecked == true;

    public AudioDeviceInfo? SelectedInputDevice => InputDeviceCombo.SelectedItem as AudioDeviceInfo;
    public AudioDeviceInfo? SelectedOutputDevice => OutputDeviceCombo.SelectedItem as AudioDeviceInfo;

    public PresetDefinition? ActivePreset => _presets?.Active;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Light visual chase for the intensity bar (UI only — audio uses OpennessBus).
        _meterTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _meterTimer.Tick += (_, _) => TickIntensityVisual();
        _meterTimer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_meterTimer is not null)
        {
            _meterTimer.Stop();
            _meterTimer = null;
        }

        LocalizationManager.LanguageChanged -= OnLanguageChanged;
        if (_presets is not null)
            _presets.ActiveChanged -= OnPresetCatalogChanged;
        DetachAudio();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RefreshPresetLabels();
        if (_audio is not null)
            ApplyAudioStatus(_audio.Status, _audio.EstimatedLatencyMs, _audio.LastError);
        else
            ApplyAudioStatus(AudioEngineStatus.Idle, 0, null);
    }

    /// <summary>Bind shared preset catalog (owned by AppShell).</summary>
    public void AttachPresets(PresetCatalog catalog)
    {
        if (_presets is not null)
            _presets.ActiveChanged -= OnPresetCatalogChanged;

        _presets = catalog;
        catalog.ActiveChanged += OnPresetCatalogChanged;
        RebuildPresetList();
        UpdateCurrentPresetLabel();
    }

    /// <summary>Bind the shared audio engine (owned by AppShell).</summary>
    public void AttachAudio(AudioPassthroughEngine engine)
    {
        DetachAudio();
        _audio = engine;
        engine.StatusChanged += OnAudioStatusChanged;
        engine.Bypass = IsBypassEnabled;
        if (_presets is not null)
            engine.ApplyPreset(_presets.Active.Params);
        RefreshAudioDevices(preferInputId: engine.InputDeviceId, preferOutputId: engine.OutputDeviceId);
        ApplyAudioStatus(engine.Status, engine.EstimatedLatencyMs, engine.LastError);
    }

    public void DetachAudio()
    {
        if (_audio is null)
            return;
        _audio.StatusChanged -= OnAudioStatusChanged;
        _audio = null;
    }

    public void RefreshAudioDevices(string? preferInputId = null, string? preferOutputId = null)
    {
        _suppressAudioDeviceChange = true;
        try
        {
            var inputs = AudioPassthroughEngine.EnumerateInputDevices();
            var outputs = AudioPassthroughEngine.EnumerateOutputDevices();

            InputDeviceCombo.ItemsSource = inputs;
            OutputDeviceCombo.ItemsSource = outputs;

            SelectDevice(InputDeviceCombo, inputs, preferInputId);
            SelectDevice(OutputDeviceCombo, outputs, preferOutputId);
        }
        finally
        {
            _suppressAudioDeviceChange = false;
        }
    }

    private static void SelectDevice(ComboBox combo, IReadOnlyList<AudioDeviceInfo> devices, string? preferId)
    {
        if (devices.Count == 0)
        {
            combo.SelectedIndex = -1;
            return;
        }

        AudioDeviceInfo? pick = null;
        if (!string.IsNullOrWhiteSpace(preferId))
            pick = devices.FirstOrDefault(d =>
                string.Equals(d.Id, preferId, StringComparison.OrdinalIgnoreCase));

        pick ??= devices.FirstOrDefault(d => d.IsDefault) ?? devices[0];
        combo.SelectedItem = pick;
    }

    private void OnAudioStatusChanged(object? sender, EventArgs e)
    {
        if (_audio is null)
            return;

        var status = _audio.Status;
        var latency = _audio.EstimatedLatencyMs;
        var error = _audio.LastError;

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ApplyAudioStatus(status, latency, error));
            return;
        }

        ApplyAudioStatus(status, latency, error);
    }

    private void ApplyAudioStatus(AudioEngineStatus status, int estimatedLatencyMs, string? errorDetail)
    {
        var (titleKey, latencyOk) = status switch
        {
            AudioEngineStatus.Starting => ("AudioStatusStarting", false),
            AudioEngineStatus.Running => ("AudioStatusRunning", true),
            AudioEngineStatus.Bypassed => ("AudioStatusBypassed", true),
            AudioEngineStatus.NoInputDevice => ("AudioNoInputTitle", false),
            AudioEngineStatus.NoOutputDevice => ("AudioNoOutputTitle", false),
            AudioEngineStatus.Denied => ("AudioDeniedTitle", false),
            AudioEngineStatus.Error => ("AudioErrorTitle", false),
            _ => ("AudioStatusIdle", false)
        };

        var detail = status switch
        {
            AudioEngineStatus.NoInputDevice => Loc("AudioNoInputDetail"),
            AudioEngineStatus.NoOutputDevice => Loc("AudioNoOutputDetail"),
            AudioEngineStatus.Denied => Loc("AudioDeniedDetail"),
            AudioEngineStatus.Error => string.IsNullOrWhiteSpace(errorDetail)
                ? Loc("AudioErrorDetail")
                : Loc("AudioErrorDetail") + " " + errorDetail,
            _ => Loc(titleKey)
        };

        AudioStatusText.Text = detail;
        AudioStatusText.Foreground = status is AudioEngineStatus.Denied
            or AudioEngineStatus.Error
            or AudioEngineStatus.NoInputDevice
            or AudioEngineStatus.NoOutputDevice
            ? (Brush)FindResource("Danger")
            : (Brush)FindResource("TextMuted");

        if (latencyOk && estimatedLatencyMs > 0)
        {
            LatencyText.Text = string.Format(Loc("LatencyMsFormat"), estimatedLatencyMs);
            LatencyDot.Background = (Brush)FindResource(
                estimatedLatencyMs <= 80 ? "Accent" : "TextMuted");
            LatencyDot.Opacity = 1;
        }
        else
        {
            LatencyText.Text = Loc("LatencyPlaceholder");
            LatencyDot.Background = (Brush)FindResource("TextMuted");
            LatencyDot.Opacity = 0.7;
        }
    }

    /// <summary>Update intensity meter from vision openness [0,1]. Audio is unaffected.</summary>
    public void SetIntensity(float openness)
    {
        _targetIntensity = Math.Clamp(openness, 0f, 1f);
        // First paint / unloaded timer: snap so the meter is never blank.
        if (_meterTimer is null || !IsLoaded)
        {
            _displayedIntensity = _targetIntensity;
            ApplyIntensityVisual(_displayedIntensity);
        }
    }

    private void TickIntensityVisual()
    {
        var delta = _targetIntensity - _displayedIntensity;
        if (Math.Abs(delta) < 0.0015f)
        {
            if (_displayedIntensity != _targetIntensity)
            {
                _displayedIntensity = _targetIntensity;
                ApplyIntensityVisual(_displayedIntensity);
            }
            return;
        }

        // ~70 ms visual feel at 60 Hz; does not touch OpennessBus / audio.
        _displayedIntensity += delta * 0.28f;
        ApplyIntensityVisual(_displayedIntensity);
    }

    private void ApplyIntensityVisual(float openness)
    {
        var trackW = IntensityTrack.ActualWidth;
        if (trackW <= 0)
            trackW = ExpandedBodyWidth - 40;
        IntensityFill.Width = trackW * openness;
        IntensityPercent.Text = $"{openness * 100:0}%";
    }

    public void SetCollapsed(bool collapsed, bool animate = true)
    {
        if (_collapsed == collapsed && PanelBody.Width == (collapsed ? 0 : ExpandedBodyWidth))
            return;

        _collapsed = collapsed;
        UpdateCollapseChrome();

        var to = collapsed ? 0d : ExpandedBodyWidth;
        if (!animate || !IsLoaded)
        {
            PanelBody.Width = to;
            PanelBody.Opacity = collapsed ? 0 : 1;
            CollapseChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        AnimateWidth(to);
    }

    private void Collapse_Click(object sender, RoutedEventArgs e)
    {
        if (_animating)
            return;
        SetCollapsed(!_collapsed, animate: true);
    }

    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        CalibrateRequested?.Invoke(this, EventArgs.Empty);
    }

    private void EditPresets_Click(object sender, RoutedEventArgs e)
    {
        EditPresetsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Bypass_Changed(object sender, RoutedEventArgs e)
    {
        PulseElement(BypassToggle);
        if (_audio is null)
            return;
        _audio.Bypass = IsBypassEnabled;
        _audio.NotifyBypassChanged();
    }

    private void AudioDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressAudioDeviceChange)
            return;
        AudioDevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PresetItem_Click(object sender, RoutedEventArgs e)
    {
        if (_presets is null)
            return;
        if (sender is not FrameworkElement { Tag: PresetListItem item })
            return;

        if (_presets.Select(item.Id))
        {
            _audio?.ApplyPreset(_presets.Active.Params);
            PulseElement(CurrentPresetCard);
            PresetChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnPresetCatalogChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(RefreshPresetSelection);
            return;
        }

        RefreshPresetSelection();
    }

    private void RebuildPresetList()
    {
        _presetItems.Clear();
        if (_presets is null)
            return;

        foreach (var p in _presets.All)
        {
            _presetItems.Add(new PresetListItem
            {
                Id = p.Id,
                NameKey = p.NameKey,
                DisplayName = ResolvePresetName(p),
                IsSelected = string.Equals(p.Id, _presets.Active.Id, StringComparison.OrdinalIgnoreCase)
            });
        }

        UpdateCurrentPresetLabel();
    }

    private void RefreshPresetSelection()
    {
        if (_presets is null)
            return;

        var activeId = _presets.Active.Id;
        foreach (var item in _presetItems)
            item.IsSelected = string.Equals(item.Id, activeId, StringComparison.OrdinalIgnoreCase);

        UpdateCurrentPresetLabel();
        _audio?.ApplyPreset(_presets.Active.Params);
    }

    private void RefreshPresetLabels()
    {
        if (_presets is null)
            return;

        foreach (var item in _presetItems)
        {
            var def = _presets.Find(item.Id);
            if (def is not null)
                item.DisplayName = ResolvePresetName(def);
        }

        UpdateCurrentPresetLabel();
    }

    private void UpdateCurrentPresetLabel()
    {
        if (_presets is null)
        {
            CurrentPresetText.Text = "—";
            return;
        }

        CurrentPresetText.Text = ResolvePresetName(_presets.Active);
    }

    /// <summary>Short opacity pulse — micro-feedback for preset / bypass (SPEC §7).</summary>
    private static void PulseElement(UIElement element)
    {
        var anim = new DoubleAnimation
        {
            From = 1,
            To = 0.55,
            Duration = TimeSpan.FromMilliseconds(90),
            AutoReverse = true,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        anim.Completed += (_, _) =>
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
        };
        element.BeginAnimation(UIElement.OpacityProperty, anim);
    }

    private static string ResolvePresetName(PresetDefinition preset)
    {
        var localized = Loc(preset.NameKey);
        return localized == preset.NameKey ? preset.DisplayName : localized;
    }

    private void AnimateWidth(double to)
    {
        _animating = true;
        var from = PanelBody.Width;
        if (double.IsNaN(from))
            from = ExpandedBodyWidth;

        var duration = TimeSpan.FromMilliseconds(AnimationMs);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

        var widthAnim = new DoubleAnimation(from, to, duration) { EasingFunction = ease };
        var opacityAnim = new DoubleAnimation(PanelBody.Opacity, to <= 0 ? 0 : 1, duration)
        {
            EasingFunction = ease
        };

        widthAnim.Completed += (_, _) =>
        {
            PanelBody.BeginAnimation(WidthProperty, null);
            PanelBody.BeginAnimation(OpacityProperty, null);
            PanelBody.Width = to;
            PanelBody.Opacity = to <= 0 ? 0 : 1;
            _animating = false;
            CollapseChanged?.Invoke(this, EventArgs.Empty);
        };

        PanelBody.BeginAnimation(WidthProperty, widthAnim);
        PanelBody.BeginAnimation(OpacityProperty, opacityAnim);
    }

    private void UpdateCollapseChrome()
    {
        CollapseButton.Content = _collapsed ? "›" : "‹";
        CollapseButton.ToolTip = _collapsed
            ? FindResource("PanelExpandTooltip")
            : FindResource("PanelCollapseTooltip");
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

    /// <summary>List row for the preset switcher.</summary>
    public sealed class PresetListItem : INotifyPropertyChanged
    {
        private string _displayName = "";
        private bool _isSelected;

        public required string Id { get; init; }
        public required string NameKey { get; init; }

        public string DisplayName
        {
            get => _displayName;
            set
            {
                if (_displayName == value) return;
                _displayName = value;
                OnPropertyChanged();
            }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
