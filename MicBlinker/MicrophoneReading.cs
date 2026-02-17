namespace MicBlinker;

public readonly record struct MicrophoneReading(
    string DeviceId,
    string DeviceName,
    bool HasActiveSession,
    bool IsMuted,
    float Peak);
