namespace CameraTune.Presets;

/// <summary>Factory presets + user overrides; active selection and disk persistence.</summary>
public sealed class PresetCatalog
{
    private readonly List<PresetDefinition> _presets;
    private readonly Dictionary<string, PresetParams> _factorySnapshot;
    private PresetDefinition _active;

    public PresetCatalog()
    {
        _presets = FactoryPresets.CreateAll().ToList();
        _factorySnapshot = _presets.ToDictionary(
            p => p.Id,
            p => p.Params.Clone(),
            StringComparer.OrdinalIgnoreCase);

        ApplyOverrides(PresetStore.LoadOverrides());
        _active = _presets[0];
    }

    public IReadOnlyList<PresetDefinition> All => _presets;

    public PresetDefinition Active => _active;

    public event EventHandler? ActiveChanged;
    public event EventHandler? CatalogChanged;

    public bool Select(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        var match = _presets.FirstOrDefault(p =>
            string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            return false;

        if (ReferenceEquals(_active, match))
            return true;

        _active = match;
        ActiveChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public PresetDefinition? Find(string id)
        => _presets.FirstOrDefault(p =>
            string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Replace params for a preset, persist, and notify.</summary>
    public bool UpdateParams(string id, PresetParams parameters, bool persist = true)
    {
        var preset = Find(id);
        if (preset is null)
            return false;

        parameters.Clamp();
        preset.Params = parameters.Clone();

        if (persist)
            PresetStore.SaveOverrides(_presets);

        if (ReferenceEquals(_active, preset))
            ActiveChanged?.Invoke(this, EventArgs.Empty);

        CatalogChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Copy params into the Custom slot and select it.</summary>
    public bool SaveAsCustom(PresetParams parameters)
    {
        var custom = Find(FactoryPresets.CustomId);
        if (custom is null)
            return false;

        parameters.Clamp();
        custom.Params = parameters.Clone();
        PresetStore.SaveOverrides(_presets);
        Select(FactoryPresets.CustomId);
        CatalogChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Restore factory params for a builtin (or Natural clone for Custom).</summary>
    public bool ResetToFactory(string id)
    {
        var preset = Find(id);
        if (preset is null)
            return false;

        if (!_factorySnapshot.TryGetValue(id, out var factoryParams))
            return false;

        preset.Params = factoryParams.Clone();
        PresetStore.SaveOverrides(_presets);

        if (ReferenceEquals(_active, preset))
            ActiveChanged?.Invoke(this, EventArgs.Empty);

        CatalogChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool IsModifiedFromFactory(string id)
    {
        var preset = Find(id);
        if (preset is null || !_factorySnapshot.TryGetValue(id, out var factory))
            return false;

        return !ParamsEqual(preset.Params, factory);
    }

    private void ApplyOverrides(IReadOnlyDictionary<string, PresetParams> overrides)
    {
        foreach (var preset in _presets)
        {
            if (overrides.TryGetValue(preset.Id, out var over))
                preset.Params = over.Clone();
        }
    }

    private static bool ParamsEqual(PresetParams a, PresetParams b)
        => Math.Abs(a.StrengthMax - b.StrengthMax) < 0.0001f
           && Math.Abs(a.RetuneSpeedMs - b.RetuneSpeedMs) < 0.01f
           && Math.Abs(a.DryWet - b.DryWet) < 0.0001f
           && Math.Abs(a.Transpose - b.Transpose) < 0.01f
           && a.SnapMode == b.SnapMode
           && string.Equals(a.Key, b.Key, StringComparison.OrdinalIgnoreCase)
           && string.Equals(a.Scale, b.Scale, StringComparison.OrdinalIgnoreCase);
}
