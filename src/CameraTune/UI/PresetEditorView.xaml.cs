using System.Windows;
using System.Windows.Controls;
using CameraTune.Localization;
using CameraTune.Presets;

namespace CameraTune.UI;

public partial class PresetEditorView : UserControl
{
    private static readonly string[] MusicalKeys =
        ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    private PresetCatalog? _catalog;
    private bool _suppress;
    private bool _dirty;
    private string? _editingId;

    public PresetEditorView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        LocalizationManager.LanguageChanged += OnLanguageChanged;
    }

    public event EventHandler? BackRequested;
    public event EventHandler? PresetApplied;

    public void AttachCatalog(PresetCatalog catalog)
    {
        _catalog = catalog;
        RebuildList();
        SelectInList(catalog.Active.Id);
        LoadForm(catalog.Active);
    }

    public void RefreshFromCatalog()
    {
        if (_catalog is null)
            return;
        RebuildList();
        var id = _editingId ?? _catalog.Active.Id;
        SelectInList(id);
        var preset = _catalog.Find(id) ?? _catalog.Active;
        LoadForm(preset);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        InitStaticCombos();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        InitStaticCombos();
        RebuildList();
        if (_catalog is not null && _editingId is not null)
        {
            var preset = _catalog.Find(_editingId);
            if (preset is not null)
                UpdateEditingChrome(preset);
        }
    }

    private void InitStaticCombos()
    {
        _suppress = true;
        try
        {
            var snapSel = SnapModeCombo.SelectedIndex;
            SnapModeCombo.Items.Clear();
            SnapModeCombo.Items.Add(Loc("SnapChromatic"));
            SnapModeCombo.Items.Add(Loc("SnapScale"));
            SnapModeCombo.SelectedIndex = snapSel is 0 or 1 ? snapSel : 0;

            var keySel = KeyCombo.SelectedItem as string;
            KeyCombo.ItemsSource = MusicalKeys;
            if (keySel is not null && MusicalKeys.Contains(keySel))
                KeyCombo.SelectedItem = keySel;
            else
                KeyCombo.SelectedItem = "C";

            var scaleSel = ScaleCombo.SelectedIndex;
            ScaleCombo.Items.Clear();
            ScaleCombo.Items.Add(Loc("ScaleMajor"));
            ScaleCombo.Items.Add(Loc("ScaleMinor"));
            ScaleCombo.SelectedIndex = scaleSel is 0 or 1 ? scaleSel : 0;
        }
        finally
        {
            _suppress = false;
        }
    }

    private void RebuildList()
    {
        if (_catalog is null)
            return;

        _suppress = true;
        try
        {
            PresetListBox.Items.Clear();
            foreach (var p in _catalog.All)
            {
                PresetListBox.Items.Add(new PresetRow
                {
                    Id = p.Id,
                    Label = ResolveName(p)
                });
            }
        }
        finally
        {
            _suppress = false;
        }
    }

    private void SelectInList(string id)
    {
        _suppress = true;
        try
        {
            for (var i = 0; i < PresetListBox.Items.Count; i++)
            {
                if (PresetListBox.Items[i] is PresetRow row &&
                    string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    PresetListBox.SelectedIndex = i;
                    return;
                }
            }
        }
        finally
        {
            _suppress = false;
        }
    }

    private void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || _catalog is null)
            return;
        if (PresetListBox.SelectedItem is not PresetRow row)
            return;

        if (_dirty && _editingId is not null)
        {
            // Discard unsaved form edits when switching — params already on disk stay.
            _dirty = false;
        }

        var preset = _catalog.Find(row.Id);
        if (preset is not null)
            LoadForm(preset);
    }

    private void LoadForm(PresetDefinition preset)
    {
        _suppress = true;
        try
        {
            _editingId = preset.Id;
            UpdateEditingChrome(preset);

            StrengthSlider.Value = preset.Params.StrengthMax;
            RetuneSlider.Value = preset.Params.RetuneSpeedMs;
            DryWetSlider.Value = preset.Params.DryWet;
            TransposeSlider.Value = preset.Params.Transpose;
            SnapModeCombo.SelectedIndex = preset.Params.SnapMode == SnapMode.Scale ? 1 : 0;

            var key = MusicalKeys.Contains(preset.Params.Key) ? preset.Params.Key : "C";
            KeyCombo.SelectedItem = key;
            ScaleCombo.SelectedIndex =
                string.Equals(preset.Params.Scale, "minor", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

            UpdateValueLabels();
            UpdateKeyScaleEnabled();
            _dirty = false;
        }
        finally
        {
            _suppress = false;
        }
    }

    private void UpdateEditingChrome(PresetDefinition preset)
    {
        EditingTitle.Text = ResolveName(preset);
        var modified = _catalog?.IsModifiedFromFactory(preset.Id) == true;
        EditingHint.Text = modified
            ? Loc("EditorHintModified")
            : Loc("EditorHint");
    }

    private void Param_Changed(object sender, RoutedEventArgs e)
    {
        // Slider Minimum/Maximum coerce Value during InitializeComponent and raise
        // ValueChanged before later named fields (e.g. DryWetValue) exist.
        if (_suppress || !IsLoaded)
            return;
        _dirty = true;
        UpdateValueLabels();
        UpdateKeyScaleEnabled();
    }

    private void Param_Changed(object sender, SelectionChangedEventArgs e)
        => Param_Changed(sender, (RoutedEventArgs)e);

    private void UpdateValueLabels()
    {
        if (StrengthValue is null || RetuneValue is null ||
            DryWetValue is null || TransposeValue is null)
            return;

        StrengthValue.Text = StrengthSlider.Value.ToString("0.00");
        RetuneValue.Text = $"{RetuneSlider.Value:0} ms";
        DryWetValue.Text = DryWetSlider.Value.ToString("0.00");
        TransposeValue.Text = $"{TransposeSlider.Value:+0;-0;0}";
    }

    private void UpdateKeyScaleEnabled()
    {
        if (SnapModeCombo is null || KeyCombo is null || ScaleCombo is null)
            return;

        var scaleMode = SnapModeCombo.SelectedIndex == 1;
        KeyCombo.IsEnabled = scaleMode;
        ScaleCombo.IsEnabled = scaleMode;
        KeyCombo.Opacity = scaleMode ? 1 : 0.45;
        ScaleCombo.Opacity = scaleMode ? 1 : 0.45;
    }

    private PresetParams ReadForm()
    {
        var p = new PresetParams
        {
            StrengthMax = (float)StrengthSlider.Value,
            RetuneSpeedMs = (float)RetuneSlider.Value,
            DryWet = (float)DryWetSlider.Value,
            Transpose = (float)TransposeSlider.Value,
            SnapMode = SnapModeCombo.SelectedIndex == 1 ? SnapMode.Scale : SnapMode.Chromatic,
            Key = KeyCombo.SelectedItem as string ?? "C",
            Scale = ScaleCombo.SelectedIndex == 1 ? "minor" : "major"
        };
        p.Clamp();
        return p;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null || _editingId is null)
            return;

        var parameters = ReadForm();
        if (!_catalog.UpdateParams(_editingId, parameters))
            return;

        _dirty = false;
        _catalog.Select(_editingId);
        RebuildList();
        SelectInList(_editingId);
        UpdateEditingChrome(_catalog.Find(_editingId)!);
        PresetApplied?.Invoke(this, EventArgs.Empty);
    }

    private void SaveAsCustom_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null)
            return;

        var parameters = ReadForm();
        if (!_catalog.SaveAsCustom(parameters))
            return;

        _dirty = false;
        _editingId = FactoryPresets.CustomId;
        RebuildList();
        SelectInList(FactoryPresets.CustomId);
        LoadForm(_catalog.Find(FactoryPresets.CustomId)!);
        PresetApplied?.Invoke(this, EventArgs.Empty);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_catalog is null || _editingId is null)
            return;

        if (!_catalog.ResetToFactory(_editingId))
            return;

        var preset = _catalog.Find(_editingId);
        if (preset is null)
            return;

        LoadForm(preset);
        PresetApplied?.Invoke(this, EventArgs.Empty);
    }

    private void Back_Click(object sender, RoutedEventArgs e)
        => BackRequested?.Invoke(this, EventArgs.Empty);

    private static string ResolveName(PresetDefinition preset)
    {
        var localized = Loc(preset.NameKey);
        return localized == preset.NameKey ? preset.DisplayName : localized;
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

    private sealed class PresetRow
    {
        public required string Id { get; init; }
        public required string Label { get; init; }
        public override string ToString() => Label;
    }
}
