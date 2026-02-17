namespace MicBlinker;

public readonly record struct MicRuntimeSnapshot(
    bool Paused,
    bool DeviceAvailable,
    bool IsMicActive,
    float Peak,
    bool SessionActive,
    bool Muted,
    float EffectiveThreshold,
    string? DeviceName,
    DateTimeOffset UpdatedAt);
