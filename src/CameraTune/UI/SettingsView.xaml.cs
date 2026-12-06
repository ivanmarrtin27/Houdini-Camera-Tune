using System.Windows;
using System.Windows.Controls;
using CameraTune.Audio;
using CameraTune.Localization;
using CameraTune.Settings;
using CameraTune.Vision;

namespace CameraTune.UI;

public partial class SettingsView : UserControl
{
    private bool _suppress;
    private IReadOnlyList<CameraDeviceInfo> _cameras = Array.Empty<CameraDeviceInfo>();

    public SettingsView()
    {
        InitializeComponent();
        LocalizationManager.LanguageChanged += (_, _) => SyncLanguageToggle();
    }

    public event EventHandler? BackRequested;
    public event EventHandler? RecalibrateRequested;
    public event EventHandler<SettingsAppliedEventArgs>? SettingsApplied;

    /// <summary>Populate fields from current settings + live device lists.</summary>
    public void Load(
        AppSettings settings,
        IReadOnlyList<CameraDeviceInfo>? cameras = null)
    {
        _suppress = true;
        try
        {
            SyncLanguageToggle();

            var inputs = AudioPassthroughEngine.EnumerateInputDevices();
            var outputs = AudioPassthroughEngine.EnumerateOutputDevices();
            InputDeviceCombo.ItemsSource = inputs;
            OutputDeviceCombo.ItemsSource = outputs;
            SelectAudio(InputDeviceCombo, inputs, settings.Audio.InputDeviceId);
            SelectAudio(OutputDeviceCombo, outputs, settings.Audio.OutputDeviceId);

            ExclusiveCheck.IsChecked = string.Equals(
                settings.Audio.WasapiMode, "exclusive", StringComparison.OrdinalIgnoreCase);
            CaptureBufferSlider.Value = settings.Audio.CaptureBufferMs;
            OutputLatencySlider.Value = settings.Audio.OutputLatencyMs;
            UpdateBufferLabels();

            _cameras = cameras ?? Array.Empty<CameraDeviceInfo>();
            CameraDeviceCombo.ItemsSource = _cameras;
            if (_cameras.Count > 0)
            {
                var cam = _cameras.FirstOrDefault(c =>
                              !string.IsNullOrEmpty(settings.Video.DeviceId) &&
                              string.Equals(c.DeviceId, settings.Video.DeviceId, StringComparison.Ordinal))
                          ?? _cameras[0];
                CameraDeviceCombo.SelectedItem = cam;
            }
            else
            {
                CameraDeviceCombo.SelectedIndex = -1;
            }

            MirrorCheck.IsChecked = settings.Video.Mirror;
            PanelCollapsedCheck.IsChecked = settings.PanelCollapsed;
        }
        finally
        {
            _suppress = false;
        }
    }

    public void SetCameraDevices(IReadOnlyList<CameraDeviceInfo> cameras)
    {
        var prefer = (CameraDeviceCombo.SelectedItem as CameraDeviceInfo)?.DeviceId;
        _cameras = cameras;
        CameraDeviceCombo.ItemsSource = _cameras;
        if (_cameras.Count == 0)
        {
            CameraDeviceCombo.SelectedIndex = -1;
            return;
        }

        var pick = _cameras.FirstOrDefault(c =>
                       prefer is not null &&
                       string.Equals(c.DeviceId, prefer, StringComparison.Ordinal))
                   ?? _cameras[0];
        CameraDeviceCombo.SelectedItem = pick;
    }

    private static void SelectAudio(ComboBox combo, IReadOnlyList<AudioDeviceInfo> devices, string? preferId)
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

    private void Buffer_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // Minimum/Maximum coerce Value during InitializeComponent before later labels exist.
        if (_suppress || !IsLoaded)
            return;
        UpdateBufferLabels();
    }

    private void UpdateBufferLabels()
    {
        if (CaptureBufferLabel is null || OutputLatencyLabel is null)
            return;

        CaptureBufferLabel.Text = $"{CaptureBufferSlider.Value:0} ms";
        OutputLatencyLabel.Text = $"{OutputLatencySlider.Value:0} ms";
    }

    private void SyncLanguageToggle()
    {
        var isEs = LocalizationManager.CurrentLanguage == LocalizationManager.Spanish;
        LangEsToggle.IsChecked = isEs;
        LangEnToggle.IsChecked = !isEs;
    }

    private void LangEs_Click(object sender, RoutedEventArgs e)
    {
        LocalizationManager.SetLanguage(LocalizationManager.Spanish);
        SettingsStore.SaveLanguage(LocalizationManager.Spanish);
        SyncLanguageToggle();
    }

    private void LangEn_Click(object sender, RoutedEventArgs e)
    {
        LocalizationManager.SetLanguage(LocalizationManager.English);
        SettingsStore.SaveLanguage(LocalizationManager.English);
        SyncLanguageToggle();
    }

    private void Recalibrate_Click(object sender, RoutedEventArgs e)
        => RecalibrateRequested?.Invoke(this, EventArgs.Empty);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var settings = SettingsStore.LoadOrDefault();
        settings.Language = LocalizationManager.CurrentLanguage;
        settings.PanelCollapsed = PanelCollapsedCheck.IsChecked == true;
        settings.Audio.InputDeviceId = (InputDeviceCombo.SelectedItem as AudioDeviceInfo)?.Id;
        settings.Audio.OutputDeviceId = (OutputDeviceCombo.SelectedItem as AudioDeviceInfo)?.Id;
        settings.Audio.WasapiMode = ExclusiveCheck.IsChecked == true ? "exclusive" : "shared";
        settings.Audio.CaptureBufferMs = (int)CaptureBufferSlider.Value;
        settings.Audio.OutputLatencyMs = (int)OutputLatencySlider.Value;
        settings.Video.DeviceId = (CameraDeviceCombo.SelectedItem as CameraDeviceInfo)?.DeviceId;
        settings.Video.Mirror = MirrorCheck.IsChecked == true;
        SettingsStore.Save(settings);

        SettingsApplied?.Invoke(this, new SettingsAppliedEventArgs(settings));
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Back_Click(object sender, RoutedEventArgs e)
        => BackRequested?.Invoke(this, EventArgs.Empty);
}

public sealed class SettingsAppliedEventArgs : EventArgs
{
    public SettingsAppliedEventArgs(AppSettings settings) => Settings = settings;
    public AppSettings Settings { get; }
}
