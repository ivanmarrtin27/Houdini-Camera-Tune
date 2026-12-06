using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using CameraTune.Settings;

namespace CameraTune.Presets;

/// <summary>Persists user preset overrides / Custom slot to AppData.</summary>
public static class PresetStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string PresetsPath => Path.Combine(SettingsStore.AppDataDirectory, "presets.json");

    public static IReadOnlyDictionary<string, PresetParams> LoadOverrides()
    {
        try
        {
            if (!File.Exists(PresetsPath))
                return new Dictionary<string, PresetParams>(StringComparer.OrdinalIgnoreCase);

            var json = File.ReadAllText(PresetsPath);
            var file = JsonSerializer.Deserialize<PresetFile>(json, JsonOptions);
            if (file?.Presets is null || file.Presets.Count == 0)
                return new Dictionary<string, PresetParams>(StringComparer.OrdinalIgnoreCase);

            var map = new Dictionary<string, PresetParams>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in file.Presets)
            {
                if (string.IsNullOrWhiteSpace(entry.Id) || entry.Params is null)
                    continue;
                entry.Params.Clamp();
                map[entry.Id] = entry.Params;
            }

            return map;
        }
        catch
        {
            return new Dictionary<string, PresetParams>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static void SaveOverrides(IEnumerable<PresetDefinition> presets)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.AppDataDirectory);

            // Persist Custom always + any builtin that differs from factory.
            var factory = FactoryPresets.CreateAll().ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
            var entries = new List<PresetFileEntry>();

            foreach (var preset in presets)
            {
                if (!factory.TryGetValue(preset.Id, out var factoryDef))
                    continue;

                var isCustom = string.Equals(preset.Id, FactoryPresets.CustomId, StringComparison.OrdinalIgnoreCase);
                var differs = isCustom || !ParamsEqual(preset.Params, factoryDef.Params);
                if (!differs)
                    continue;

                entries.Add(new PresetFileEntry
                {
                    Id = preset.Id,
                    Name = preset.DisplayName,
                    Params = preset.Params.Clone()
                });
            }

            var file = new PresetFile { Version = 1, Presets = entries };
            var json = JsonSerializer.Serialize(file, JsonOptions);
            File.WriteAllText(PresetsPath, json);
        }
        catch
        {
            // Best-effort.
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

    private sealed class PresetFile
    {
        public int Version { get; set; } = 1;
        public List<PresetFileEntry> Presets { get; set; } = new();
    }

    private sealed class PresetFileEntry
    {
        public string Id { get; set; } = "";
        public string? Name { get; set; }
        public PresetParams? Params { get; set; }
    }
}
