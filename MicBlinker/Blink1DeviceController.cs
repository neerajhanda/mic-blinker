using HidSharp;
using Microsoft.Extensions.Logging;

namespace MicBlinker;

public sealed class Blink1DeviceController : IDisposable
{
    private const int VendorId = 0x27B8;
    private const int ProductId = 0x01ED;
    private const byte ReportId = 0x01;
    private const int ReportLength = 9;

    private readonly ILogger<Blink1DeviceController> _logger;

    private HidStream? _stream;
    private bool _missingDeviceLogged;

    public Blink1DeviceController(ILogger<Blink1DeviceController> logger)
    {
        _logger = logger;
    }

    public void SetRgb(byte red, byte green, byte blue)
    {
        if (!EnsureConnected())
        {
            return;
        }

        var report = new byte[ReportLength];
        report[0] = ReportId;
        report[1] = (byte)'n';
        report[2] = red;
        report[3] = green;
        report[4] = blue;

        try
        {
            _stream!.SetFeature(report);
            _missingDeviceLogged = false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed writing to blink(1). Will retry connection.");
            Disconnect();
        }
    }

    public void TurnOff() => SetRgb(0, 0, 0);

    private bool EnsureConnected()
    {
        if (_stream is not null)
        {
            return true;
        }

        HidDevice? device = DeviceList
            .Local
            .GetHidDevices(VendorId, ProductId)
            .FirstOrDefault(d => d.GetMaxFeatureReportLength() >= ReportLength);

        if (device is null)
        {
            if (!_missingDeviceLogged)
            {
                _logger.LogWarning("No blink(1) device found (VID 0x27B8 PID 0x01ED).");
                _missingDeviceLogged = true;
            }

            return false;
        }

        if (!device.TryOpen(out _stream))
        {
            _logger.LogWarning("Found blink(1), but failed to open it. It may be in use by another app.");
            return false;
        }

        _stream.ReadTimeout = 50;
        _stream.WriteTimeout = 50;
        _logger.LogInformation("Connected to blink(1): {ProductName}", device.GetProductName());
        return true;
    }

    private void Disconnect()
    {
        _stream?.Dispose();
        _stream = null;
    }

    public void Dispose()
    {
        Disconnect();
    }
}
