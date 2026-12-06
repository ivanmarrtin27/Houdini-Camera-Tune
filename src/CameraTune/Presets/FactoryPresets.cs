namespace CameraTune.Presets;

/// <summary>
/// Six factory presets tuned to be audibly distinct with SoundTouch + YIN correction.
/// Quality is "demo-credible", not commercial Autotune — see docs/FASES Spike C notes.
/// </summary>
public static class FactoryPresets
{
    public const string NaturalId = "natural";
    public const string PopSoftId = "pop-soft";
    public const string PopHardId = "pop-hard";
    public const string RobotId = "robot";
    public const string TPainId = "t-pain";
    public const string CustomId = "custom";

    public static IReadOnlyList<PresetDefinition> CreateAll()
    {
        var natural = Make(NaturalId, "PresetNatural", "Natural", new PresetParams
        {
            StrengthMax = 0.38f,
            RetuneSpeedMs = 140f,
            DryWet = 0.50f,
            SnapMode = SnapMode.Chromatic,
            Transpose = 0f
        });

        var popSoft = Make(PopSoftId, "PresetPopSoft", "Pop Soft", new PresetParams
        {
            StrengthMax = 0.62f,
            RetuneSpeedMs = 70f,
            DryWet = 0.78f,
            Key = "C",
            Scale = "major",
            SnapMode = SnapMode.Scale,
            Transpose = 0f
        });

        var popHard = Make(PopHardId, "PresetPopHard", "Pop Hard", new PresetParams
        {
            StrengthMax = 0.92f,
            RetuneSpeedMs = 22f,
            DryWet = 0.96f,
            SnapMode = SnapMode.Chromatic,
            Transpose = 0f
        });

        // Near-instant snap → stepped / metallic. Distinct from T-Pain's hard-tune glide.
        var robot = Make(RobotId, "PresetRobot", "Robot", new PresetParams
        {
            StrengthMax = 1.0f,
            RetuneSpeedMs = 2f,
            DryWet = 1.0f,
            SnapMode = SnapMode.Chromatic,
            Transpose = 0f
        });

        var tpain = Make(TPainId, "PresetTPain", "T-Pain", new PresetParams
        {
            StrengthMax = 1.0f,
            RetuneSpeedMs = 12f,
            DryWet = 1.0f,
            SnapMode = SnapMode.Chromatic,
            Transpose = 0f
        });

        // Custom starts as a Natural clone; user edits persist via PresetStore.
        var custom = Make(CustomId, "PresetCustom", "Custom", natural.Params.Clone(), builtin: false);

        return new[] { natural, popSoft, popHard, robot, tpain, custom };
    }

    private static PresetDefinition Make(
        string id, string nameKey, string displayName, PresetParams parameters, bool builtin = true)
        => new()
        {
            Id = id,
            NameKey = nameKey,
            DisplayName = displayName,
            Builtin = builtin,
            Params = parameters
        };
}
