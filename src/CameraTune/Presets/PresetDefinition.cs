namespace CameraTune.Presets;

public sealed class PresetDefinition
{
    public required string Id { get; init; }
    public required string NameKey { get; init; }
    public required string DisplayName { get; init; }
    public bool Builtin { get; init; } = true;
    public required PresetParams Params { get; set; }
}
