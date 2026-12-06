namespace CameraTune.Audio;

/// <summary>WASAPI endpoint summary for UI combo boxes.</summary>
public sealed class AudioDeviceInfo
{
    public required string Id { get; init; }
    public required string FriendlyName { get; init; }
    public bool IsDefault { get; init; }

    public override string ToString() => FriendlyName;
}
