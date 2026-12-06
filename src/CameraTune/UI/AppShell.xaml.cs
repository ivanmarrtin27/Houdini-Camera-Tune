using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using CameraTune.Audio;
using CameraTune.Localization;
using CameraTune.Presets;
using CameraTune.Settings;
using CameraTune.Vision;
using CameraTune.Vision.Calibration;

namespace CameraTune.UI;

public partial class AppShell : UserControl
{
    private enum ShellView { Main, Editor, Settings }

    private bool _promptedCalibration;
    private AudioPassthroughEngine? _audio;
    private PresetCatalog? _presets;
    private ShellView _view = ShellView.Main;
    private System.Windows.Threading.DispatcherTimer? _intensityTimer;

    public AppShell()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        LocalizationManager.LanguageChanged += (_, _) => SyncLanguageToggle();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SyncLanguageToggle();
        ControlPanel.CalibrateRequested += OnCalibrateRequested;
        ControlPanel.AudioDevicesChanged += OnAudioDevicesChanged;
        ControlPanel.PresetChanged += OnPresetChanged;
        ControlPanel.CollapseChanged += OnPanelCollapseChanged;
        ControlPanel.EditPresetsRequested += OnEditPresetsRequested;
        CameraStage.HandEngineReady += OnHandEngineReady;
        CameraStage.DevicesChanged += OnCameraDevicesChanged;
        CameraStage.SelectedDeviceChanged += OnCameraSelectedChanged;

        PresetEditor.BackRequested += (_, _) => ShowView(ShellView.Main);
        PresetEditor.PresetApplied += OnEditorPresetApplied;
        SettingsPage.BackRequested += (_, _) => ShowView(ShellView.Main);
        SettingsPage.RecalibrateRequested += OnSettingsRecalibrate;
        SettingsPage.SettingsApplied += OnSettingsApplied;

        _intensityTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _intensityTimer.Tick += (_, _) =>
        {
            var engine = CameraStage.HandEngine;
            float openness;
            if (engine is not null)
            {
                openness = engine.HandPresent ? engine.LatestOpenness : 0f;
                OpennessBus.Publish(openness);
            }
            else
            {
                openness = OpennessBus.Current;
            }

            ControlPanel.SetIntensity(openness);
        };
        _intensityTimer.Start();

        InitPresetsAndSettings();
        StartAudioEngine();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_intensityTimer is not null)
        {
            _intensityTimer.Stop();
            _intensityTimer = null;
        }

        ControlPanel.CalibrateRequested -= OnCalibrateRequested;
        ControlPanel.AudioDevicesChanged -= OnAudioDevicesChanged;
        ControlPanel.PresetChanged -= OnPresetChanged;
        ControlPanel.CollapseChanged -= OnPanelCollapseChanged;
        ControlPanel.EditPresetsRequested -= OnEditPresetsRequested;
        CameraStage.HandEngineReady -= OnHandEngineReady;
        CameraStage.DevicesChanged -= OnCameraDevicesChanged;
        CameraStage.SelectedDeviceChanged -= OnCameraSelectedChanged;
        ControlPanel.DetachAudio();
        _audio?.Dispose();
        _audio = null;
    }

    private void InitPresetsAndSettings()
    {
        var settings = SettingsStore.LoadOrDefault();

        _presets = new PresetCatalog();
        if (!_presets.Select(settings.LastPresetId))
            _presets.Select(FactoryPresets.NaturalId);

        ControlPanel.AttachPresets(_presets);
        PresetEditor.AttachCatalog(_presets);

        ControlPanel.SetCollapsed(settings.PanelCollapsed, animate: false);
        CameraStage.PreferredDeviceId = settings.Video.DeviceId;
        CameraStage.SetMirror(settings.Video.Mirror);
    }

    private void OnCalibrateRequested(object? sender, EventArgs e)
        => OpenCalibrationWizard(force: true);

    private void OnSettingsRecalibrate(object? sender, EventArgs e)
    {
        ShowView(ShellView.Main);
        OpenCalibrationWizard(force: true);
    }

    private void OnAudioDevicesChanged(object? sender, EventArgs e)
    {
        PersistAudioDevicesFromPanel();
        RestartAudioFromPanel();
    }

    private void OnPresetChanged(object? sender, EventArgs e)
    {
        if (_presets is null)
            return;
        SettingsStore.SaveLastPresetId(_presets.Active.Id);
    }

    private void OnPanelCollapseChanged(object? sender, EventArgs e)
        => SettingsStore.SavePanelCollapsed(ControlPanel.IsCollapsed);

    private void OnEditPresetsRequested(object? sender, EventArgs e)
    {
        if (_presets is null)
            return;
        PresetEditor.AttachCatalog(_presets);
        ShowView(ShellView.Editor);
    }

    private void OnEditorPresetApplied(object? sender, EventArgs e)
    {
        if (_presets is null || _audio is null)
            return;
        _audio.ApplyPreset(_presets.Active.Params);
        ControlPanel.AttachPresets(_presets);
        SettingsStore.SaveLastPresetId(_presets.Active.Id);
    }

    private void OnSettingsApplied(object? sender, SettingsAppliedEventArgs e)
    {
        var s = e.Settings;
        ControlPanel.SetCollapsed(s.PanelCollapsed, animate: true);
        CameraStage.PreferredDeviceId = s.Video.DeviceId;
        CameraStage.SetMirror(s.Video.Mirror);

        if (!string.IsNullOrWhiteSpace(s.Video.DeviceId))
            CameraStage.TrySelectDevice(s.Video.DeviceId);

        ControlPanel.RefreshAudioDevices(s.Audio.InputDeviceId, s.Audio.OutputDeviceId);
        RestartAudioFromSettings(s);
    }

    private void OnCameraDevicesChanged(object? sender, EventArgs e)
        => SettingsPage.SetCameraDevices(CameraStage.CurrentDevices);

    private void OnCameraSelectedChanged(object? sender, EventArgs e)
    {
        var id = CameraStage.SelectedDeviceId;
        if (string.IsNullOrWhiteSpace(id))
            return;
        SettingsStore.Update(s => s.Video.DeviceId = id);
    }

    private void StartAudioEngine()
    {
        _audio?.Dispose();
        _audio = new AudioPassthroughEngine();
        if (_presets is not null)
            _audio.ApplyPreset(_presets.Active.Params);
        ControlPanel.AttachAudio(_audio);

        var settings = SettingsStore.LoadOrDefault();
        ControlPanel.RefreshAudioDevices(settings.Audio.InputDeviceId, settings.Audio.OutputDeviceId);
        RestartAudioFromSettings(settings);
    }

    private void RestartAudioFromPanel()
    {
        var settings = SettingsStore.LoadOrDefault();
        settings.Audio.InputDeviceId = ControlPanel.SelectedInputDevice?.Id ?? settings.Audio.InputDeviceId;
        settings.Audio.OutputDeviceId = ControlPanel.SelectedOutputDevice?.Id ?? settings.Audio.OutputDeviceId;
        RestartAudioFromSettings(settings);
    }

    private void RestartAudioFromSettings(AppSettings settings)
    {
        if (_audio is null)
            return;

        _audio.UseExclusiveMode = string.Equals(
            settings.Audio.WasapiMode, "exclusive", StringComparison.OrdinalIgnoreCase);
        _audio.Bypass = ControlPanel.IsBypassEnabled;
        if (_presets is not null)
            _audio.ApplyPreset(_presets.Active.Params);

        var inputId = ControlPanel.SelectedInputDevice?.Id ?? settings.Audio.InputDeviceId;
        var outputId = ControlPanel.SelectedOutputDevice?.Id ?? settings.Audio.OutputDeviceId;

        try
        {
            _audio.Start(
                inputId,
                outputId,
                settings.Audio.CaptureBufferMs,
                settings.Audio.OutputLatencyMs);
        }
        catch
        {
            // Status/error surfaced via StatusChanged
        }
    }

    private void PersistAudioDevicesFromPanel()
    {
        SettingsStore.Update(s =>
        {
            s.Audio.InputDeviceId = ControlPanel.SelectedInputDevice?.Id ?? s.Audio.InputDeviceId;
            s.Audio.OutputDeviceId = ControlPanel.SelectedOutputDevice?.Id ?? s.Audio.OutputDeviceId;
        });
    }

    private void OnHandEngineReady(object? sender, EventArgs e)
    {
        if (_promptedCalibration)
            return;
        _promptedCalibration = true;

        if (!CalibrationStore.HasPersistedCalibration())
        {
            Dispatcher.BeginInvoke(new Action(() => OpenCalibrationWizard(force: false)),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private void OpenCalibrationWizard(bool force)
    {
        var engine = CameraStage.HandEngine;
        if (engine is null)
        {
            MessageBox.Show(
                Loc("VisionNotReady"),
                Loc("CalibrateLabel"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var allowSkip = CalibrationStore.HasPersistedCalibration();
        if (!force)
            allowSkip = CalibrationStore.HasPersistedCalibration();

        var wizard = new CalibrationWizard(engine, allowSkip)
        {
            Owner = Window.GetWindow(this)
        };
        wizard.ShowDialog();
    }

    private void ShowView(ShellView view)
    {
        _view = view;
        MainStage.Visibility = view == ShellView.Main ? Visibility.Visible : Visibility.Collapsed;
        PresetEditor.Visibility = view == ShellView.Editor ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = view == ShellView.Settings ? Visibility.Visible : Visibility.Collapsed;

        if (view == ShellView.Editor && _presets is not null)
            PresetEditor.RefreshFromCatalog();

        if (view == ShellView.Settings)
        {
            var settings = SettingsStore.LoadOrDefault();
            SettingsPage.Load(settings, CameraStage.CurrentDevices);
        }

        // Short fade-in of the active view (UI only; audio/vision keep running).
        FrameworkElement? active = view switch
        {
            ShellView.Main => MainStage,
            ShellView.Editor => PresetEditor,
            _ => SettingsPage
        };
        FadeIn(active);
    }

    private static void FadeIn(FrameworkElement element)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 0;
        var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        anim.Completed += (_, _) =>
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
        };
        element.BeginAnimation(UIElement.OpacityProperty, anim);
    }

    private void SyncLanguageToggle()
    {
        var isEs = LocalizationManager.CurrentLanguage == LocalizationManager.Spanish;
        LangEsButton.IsChecked = isEs;
        LangEnButton.IsChecked = !isEs;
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

    private void Settings_Click(object sender, RoutedEventArgs e)
        => ShowView(ShellView.Settings);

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
