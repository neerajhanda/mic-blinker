using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Runtime.InteropServices;

namespace MicBlinker;

public sealed class MicrophoneActivityReader : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator;
    private readonly ILogger<MicrophoneActivityReader> _logger;
    private MMDevice? _captureDevice;
    private string? _lastErrorSignature;
    private DateTimeOffset _lastErrorAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastNoDeviceLogAt = DateTimeOffset.MinValue;
    private string? _lastSelectedUnavailableDeviceId;
    private DateTimeOffset _lastSelectedUnavailableAt = DateTimeOffset.MinValue;

    public MicrophoneActivityReader(ILogger<MicrophoneActivityReader> logger)
    {
        _logger = logger;
        _enumerator = new MMDeviceEnumerator();
    }

    public bool TryRead(bool useCommunicationsRole, string? selectedDeviceId, out MicrophoneReading reading)
    {
        try
        {
            EnsureCaptureDevice(useCommunicationsRole, selectedDeviceId);

            if (_captureDevice is null)
            {
                reading = default;
                return false;
            }

            var sessions = _captureDevice.AudioSessionManager.Sessions;
            var hasActiveSession = false;

            for (var i = 0; i < sessions.Count; i++)
            {
                using AudioSessionControl session = sessions[i];
                if (session.State == AudioSessionState.AudioSessionStateActive)
                {
                    hasActiveSession = true;
                    break;
                }
            }

            var isMuted = _captureDevice.AudioEndpointVolume.Mute;
            var peak = _captureDevice.AudioMeterInformation.MasterPeakValue;

            reading = new MicrophoneReading(
                _captureDevice.ID,
                _captureDevice.FriendlyName,
                hasActiveSession,
                isMuted,
                peak);

            return true;
        }
        catch (Exception ex)
        {
            LogReadFailure(ex);
            ReplaceCaptureDevice(null);
            reading = default;
            return false;
        }
    }

    private void EnsureCaptureDevice(bool useCommunicationsRole, string? selectedDeviceId)
    {
        var normalizedSelectedId = string.IsNullOrWhiteSpace(selectedDeviceId) ? null : selectedDeviceId.Trim();
        MMDevice? defaultCapture;

        if (normalizedSelectedId is not null)
        {
            defaultCapture = TryGetSelectedCaptureDevice(normalizedSelectedId);
            if (defaultCapture is null)
            {
                LogSelectedDeviceUnavailable(normalizedSelectedId);
                ReplaceCaptureDevice(null);
                return;
            }
        }
        else
        {
            var preferredRole = useCommunicationsRole ? Role.Communications : Role.Multimedia;
            var fallbackRole = useCommunicationsRole ? Role.Multimedia : Role.Communications;

            defaultCapture =
                TryGetDefaultCaptureDevice(preferredRole) ??
                TryGetDefaultCaptureDevice(fallbackRole) ??
                TryGetFirstCaptureDevice(DeviceState.Active) ??
                TryGetFirstCaptureDevice(DeviceState.Active | DeviceState.Unplugged | DeviceState.Disabled | DeviceState.NotPresent);
        }

        if (defaultCapture is null)
        {
            LogNoCaptureDeviceFound();
            ReplaceCaptureDevice(null);
            return;
        }

        if (_captureDevice is not null && string.Equals(_captureDevice.ID, defaultCapture.ID, StringComparison.Ordinal))
        {
            defaultCapture.Dispose();
            return;
        }

        _logger.LogInformation("Using microphone: {Name}", defaultCapture.FriendlyName);
        ReplaceCaptureDevice(defaultCapture);
    }

    private MMDevice? TryGetSelectedCaptureDevice(string selectedDeviceId)
    {
        try
        {
            var device = _enumerator.GetDevice(selectedDeviceId);
            if (device.DataFlow != DataFlow.Capture)
            {
                device.Dispose();
                return null;
            }

            return device;
        }
        catch (COMException ex)
        {
            _logger.LogDebug(ex, "Selected capture device {DeviceId} is unavailable.", selectedDeviceId);
            return null;
        }
    }

    private MMDevice? TryGetDefaultCaptureDevice(Role role)
    {
        try
        {
            return _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, role);
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070490))
        {
            // No default endpoint available (device not found).
            _logger.LogDebug("No default capture endpoint for role {Role}.", role);
            return null;
        }
        catch (COMException ex)
        {
            // Other COM errors.
            _logger.LogDebug(ex, "Failed to get default capture endpoint for role {Role}.", role);
            return null;
        }
    }

    private MMDevice? TryGetFirstCaptureDevice(DeviceState states)
    {
        MMDeviceCollection devices;
        try
        {
            devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, states);
        }
        catch (COMException ex)
        {
            _logger.LogDebug(ex, "Failed to enumerate capture endpoints for states {States}.", states);
            return null;
        }

        _logger.LogDebug("Found {Count} capture device(s) with state(s) {States}.", devices.Count, states);

        for (var i = 0; i < devices.Count; i++)
        {
            MMDevice? candidate = null;
            try
            {
                candidate = devices[i];
                if (candidate is null)
                {
                    _logger.LogDebug("Device at index {Index} is null.", i);
                    continue;
                }

                _logger.LogDebug("Selected first available device: {Name} [{State}].", candidate.FriendlyName, candidate.State);

                // Keep this instance (don't dispose in finally when returning).
                var selected = candidate;
                candidate = null;
                return selected;
            }
            catch (COMException ex)
            {
                _logger.LogDebug(ex, "Failed to read capture device at index {Index}.", i);
            }
            finally
            {
                candidate?.Dispose();
            }
        }

        _logger.LogDebug("No usable device found in collection of {Count} device(s).", devices.Count);
        return null;
    }

    private void LogNoCaptureDeviceFound()
    {
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastNoDeviceLogAt) < TimeSpan.FromSeconds(10))
        {
            return;
        }

        _lastNoDeviceLogAt = now;
        var inventory = GetCaptureInventorySummary();
        _logger.LogWarning(
            "No usable capture device found. Check Sound settings for a default input device and ensure it is enabled. Capture inventory: {Inventory}",
            inventory);
    }

    private void LogSelectedDeviceUnavailable(string selectedDeviceId)
    {
        var now = DateTimeOffset.UtcNow;
        var shouldLog = !string.Equals(_lastSelectedUnavailableDeviceId, selectedDeviceId, StringComparison.Ordinal)
            || (now - _lastSelectedUnavailableAt) > TimeSpan.FromSeconds(10);

        if (!shouldLog)
        {
            return;
        }

        _lastSelectedUnavailableAt = now;
        _lastSelectedUnavailableDeviceId = selectedDeviceId;
        _logger.LogWarning("Selected microphone is unavailable: {DeviceId}", selectedDeviceId);
    }

    private string GetCaptureInventorySummary()
    {
        try
        {
            var states = DeviceState.Active | DeviceState.Unplugged | DeviceState.Disabled | DeviceState.NotPresent;
            var devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, states);
            if (devices.Count == 0)
            {
                return "none";
            }

            var items = new List<string>(devices.Count);
            for (var i = 0; i < devices.Count; i++)
            {
                MMDevice? device = null;
                try
                {
                    device = devices[i];
                    if (device is null)
                    {
                        continue;
                    }

                    items.Add($"{device.FriendlyName} [{device.State}]");
                }
                finally
                {
                    device?.Dispose();
                }
            }

            return items.Count == 0 ? "none" : string.Join("; ", items);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Unable to build capture inventory summary.");
            return "unknown";
        }
    }

    private void ReplaceCaptureDevice(MMDevice? replacement)
    {
        _captureDevice?.Dispose();
        _captureDevice = replacement;
    }

    private void LogReadFailure(Exception ex)
    {
        var signature = $"{ex.GetType().Name}:{ex.HResult:X}";
        var now = DateTimeOffset.UtcNow;
        var shouldLog = !string.Equals(signature, _lastErrorSignature, StringComparison.Ordinal)
            || (now - _lastErrorAt) > TimeSpan.FromSeconds(10);

        if (!shouldLog)
        {
            return;
        }

        _lastErrorSignature = signature;
        _lastErrorAt = now;
        _logger.LogWarning(ex, "Unable to read microphone state.");
    }

    public void Dispose()
    {
        ReplaceCaptureDevice(null);
        _enumerator.Dispose();
    }
}
