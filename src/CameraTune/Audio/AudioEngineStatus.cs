namespace CameraTune.Audio;

public enum AudioEngineStatus
{
    Idle,
    Starting,
    Running,
    Bypassed,
    NoInputDevice,
    NoOutputDevice,
    Denied,
    Error
}
