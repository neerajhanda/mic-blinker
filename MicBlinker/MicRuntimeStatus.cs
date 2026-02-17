namespace MicBlinker;

public sealed class MicRuntimeStatus
{
    private readonly object _gate = new();

    private MicRuntimeSnapshot _snapshot = new(
        Paused: false,
        DeviceAvailable: false,
        IsMicActive: false,
        Peak: 0,
        SessionActive: false,
        Muted: false,
        EffectiveThreshold: 0,
        DeviceName: null,
        UpdatedAt: DateTimeOffset.MinValue);

    public void Update(MicRuntimeSnapshot snapshot)
    {
        lock (_gate)
        {
            _snapshot = snapshot;
        }
    }

    public MicRuntimeSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return _snapshot;
        }
    }
}
