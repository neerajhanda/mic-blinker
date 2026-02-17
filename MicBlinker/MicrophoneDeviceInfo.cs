using NAudio.CoreAudioApi;

namespace MicBlinker;

public readonly record struct MicrophoneDeviceInfo(
    string Id,
    string Name,
    DeviceState State,
    bool IsDefaultMultimedia,
    bool IsDefaultCommunications);
