using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MicBlinker;

public sealed class MicBlinkWorker : BackgroundService
{
    private readonly IOptionsMonitor<AppOptions> _optionsMonitor;
    private readonly RuntimeControlState _controlState;
    private readonly MicRuntimeStatus _runtimeStatus;
    private readonly MicrophoneActivityReader _microphoneActivityReader;
    private readonly Blink1DeviceController _blink1;
    private readonly ILogger<MicBlinkWorker> _logger;

    public MicBlinkWorker(
        IOptionsMonitor<AppOptions> optionsMonitor,
        RuntimeControlState controlState,
        MicRuntimeStatus runtimeStatus,
        MicrophoneActivityReader microphoneActivityReader,
        Blink1DeviceController blink1,
        ILogger<MicBlinkWorker> logger)
    {
        _optionsMonitor = optionsMonitor;
        _controlState = controlState;
        _runtimeStatus = runtimeStatus;
        _microphoneActivityReader = microphoneActivityReader;
        _blink1 = blink1;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var startupOptions = _optionsMonitor.CurrentValue;
        _logger.LogInformation(
            "Mic blinker started. Threshold={Threshold}, RequireActiveSession={RequireSession}, Poll={PollMs}ms, Blink={BlinkMs}ms",
            startupOptions.ActivePeakThreshold,
            startupOptions.RequireActiveSession,
            startupOptions.PollIntervalMs,
            startupOptions.BlinkIntervalMs);

        try
        {
            var isMicActive = false;
            var ledOn = false;
            var nextBlinkAt = DateTimeOffset.UtcNow;

            while (!stoppingToken.IsCancellationRequested)
            {
                var options = _optionsMonitor.CurrentValue;
                var (paused, _, selectedDeviceId) = _controlState.GetSnapshot();
                var effectiveThreshold = _controlState.GetEffectiveThreshold(options.ActivePeakThreshold);

                if (paused)
                {
                    if (isMicActive || ledOn)
                    {
                        _blink1.TurnOff();
                        isMicActive = false;
                        ledOn = false;
                    }

                    _runtimeStatus.Update(new MicRuntimeSnapshot(
                        Paused: true,
                        DeviceAvailable: true,
                        IsMicActive: false,
                        Peak: 0,
                        SessionActive: false,
                        Muted: false,
                        EffectiveThreshold: effectiveThreshold,
                        DeviceName: null,
                        UpdatedAt: DateTimeOffset.UtcNow));

                    await Delay(options.PollIntervalMs, stoppingToken);
                    continue;
                }

                if (!_microphoneActivityReader.TryRead(options.UseCommunicationsRole, selectedDeviceId, out var reading))
                {
                    if (isMicActive || ledOn)
                    {
                        _blink1.TurnOff();
                        isMicActive = false;
                        ledOn = false;
                    }

                    _runtimeStatus.Update(new MicRuntimeSnapshot(
                        Paused: false,
                        DeviceAvailable: false,
                        IsMicActive: false,
                        Peak: 0,
                        SessionActive: false,
                        Muted: false,
                        EffectiveThreshold: effectiveThreshold,
                        DeviceName: null,
                        UpdatedAt: DateTimeOffset.UtcNow));

                    await Delay(options.PollIntervalMs, stoppingToken);
                    continue;
                }

                var activeByPeak = reading.Peak >= effectiveThreshold;
                var activeBySession = !options.RequireActiveSession || reading.HasActiveSession;
                var micActiveNow = !reading.IsMuted && activeByPeak && activeBySession;

                _runtimeStatus.Update(new MicRuntimeSnapshot(
                    Paused: false,
                    DeviceAvailable: true,
                    IsMicActive: micActiveNow,
                    Peak: reading.Peak,
                    SessionActive: reading.HasActiveSession,
                    Muted: reading.IsMuted,
                    EffectiveThreshold: effectiveThreshold,
                    DeviceName: reading.DeviceName,
                    UpdatedAt: DateTimeOffset.UtcNow));

                if (micActiveNow != isMicActive)
                {
                    _logger.LogInformation(
                        "Mic active changed: {Active} (Device={Device}, Peak={Peak:F3}, SessionActive={SessionActive}, Muted={Muted})",
                        micActiveNow,
                        reading.DeviceName,
                        reading.Peak,
                        reading.HasActiveSession,
                        reading.IsMuted);

                    isMicActive = micActiveNow;
                    nextBlinkAt = DateTimeOffset.UtcNow;
                }

                if (micActiveNow)
                {
                    var now = DateTimeOffset.UtcNow;
                    if (now >= nextBlinkAt)
                    {
                        ledOn = !ledOn;
                        if (ledOn)
                        {
                            _blink1.SetRgb((byte)options.Red, (byte)options.Green, (byte)options.Blue);
                        }
                        else
                        {
                            _blink1.TurnOff();
                        }

                        nextBlinkAt = now.AddMilliseconds(options.BlinkIntervalMs);
                    }
                }
                else if (ledOn)
                {
                    _blink1.TurnOff();
                    ledOn = false;
                }

                await Delay(options.PollIntervalMs, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _blink1.TurnOff();
        }
    }

    private static Task Delay(int pollIntervalMs, CancellationToken stoppingToken)
    {
        return Task.Delay(pollIntervalMs, stoppingToken);
    }
}
