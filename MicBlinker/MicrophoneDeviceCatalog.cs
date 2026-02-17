using NAudio.CoreAudioApi;
using System.Runtime.InteropServices;

namespace MicBlinker;

public sealed class MicrophoneDeviceCatalog
{
    public IReadOnlyList<MicrophoneDeviceInfo> GetCaptureDevices()
    {
        using var enumerator = new MMDeviceEnumerator();

        var defaultMultimediaId = TryGetDefaultId(enumerator, Role.Multimedia);
        var defaultCommunicationsId = TryGetDefaultId(enumerator, Role.Communications);

        var states = DeviceState.Active | DeviceState.Disabled | DeviceState.Unplugged;
        var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, states);

        var items = new List<MicrophoneDeviceInfo>(devices.Count);

        for (var i = 0; i < devices.Count; i++)
        {
            using MMDevice device = devices[i];

            items.Add(new MicrophoneDeviceInfo(
                Id: device.ID,
                Name: device.FriendlyName,
                State: device.State,
                IsDefaultMultimedia: string.Equals(device.ID, defaultMultimediaId, StringComparison.Ordinal),
                IsDefaultCommunications: string.Equals(device.ID, defaultCommunicationsId, StringComparison.Ordinal)));
        }

        return items
            .OrderByDescending(d => d.State.HasFlag(DeviceState.Active))
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? TryGetDefaultId(MMDeviceEnumerator enumerator, Role role)
    {
        try
        {
            if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, role))
            {
                return null;
            }

            using var endpoint = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, role);
            return endpoint.ID;
        }
        catch (COMException)
        {
            return null;
        }
    }
}
