using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NAudio.CoreAudioApi;

namespace MicBlinker;

public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly RuntimeControlState _controlState;
    private readonly MicRuntimeStatus _runtimeStatus;
    private readonly MicrophoneDeviceCatalog _deviceCatalog;
    private readonly IOptionsMonitor<AppOptions> _optionsMonitor;
    private readonly IHostApplicationLifetime _hostLifetime;
    private readonly ILogger<TrayApplicationContext> _logger;

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _pauseResumeItem;
    private readonly ToolStripMenuItem _microphonesMenu;
    private readonly ToolStripMenuItem _thresholdItem;
    private readonly ToolStripMenuItem _resetThresholdItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly System.Windows.Forms.Timer _timer;

    private ThresholdForm? _thresholdForm;

    public TrayApplicationContext(
        RuntimeControlState controlState,
        MicRuntimeStatus runtimeStatus,
        MicrophoneDeviceCatalog deviceCatalog,
        IOptionsMonitor<AppOptions> optionsMonitor,
        IHostApplicationLifetime hostLifetime,
        ILogger<TrayApplicationContext> logger)
    {
        _controlState = controlState;
        _runtimeStatus = runtimeStatus;
        _deviceCatalog = deviceCatalog;
        _optionsMonitor = optionsMonitor;
        _hostLifetime = hostLifetime;
        _logger = logger;

        var menu = new ContextMenuStrip();

        _statusItem = new ToolStripMenuItem("Mic status: starting")
        {
            Enabled = false
        };

        _pauseResumeItem = new ToolStripMenuItem("Pause monitoring", null, (_, _) => TogglePause());
        _microphonesMenu = new ToolStripMenuItem("Microphone");
        _microphonesMenu.DropDownOpening += (_, _) => RebuildMicrophoneMenu();
        _thresholdItem = new ToolStripMenuItem("Adjust threshold...", null, (_, _) => OpenThresholdDialog());
        _resetThresholdItem = new ToolStripMenuItem("Use default threshold", null, (_, _) => ResetThreshold());
        _exitItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitRequested());

        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_pauseResumeItem);
        menu.Items.Add(_microphonesMenu);
        menu.Items.Add(_thresholdItem);
        menu.Items.Add(_resetThresholdItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Information,
            Visible = true,
            ContextMenuStrip = menu,
            Text = "MicBlinker"
        };

        _notifyIcon.DoubleClick += (_, _) => TogglePause();

        _timer = new System.Windows.Forms.Timer
        {
            Interval = 500
        };
        _timer.Tick += (_, _) => RefreshUi();
        _timer.Start();

        _controlState.Changed += HandleControlStateChanged;

        RebuildMicrophoneMenu();
        RefreshUi();

        _logger.LogInformation("Tray mode started.");
    }

    protected override void ExitThreadCore()
    {
        _controlState.Changed -= HandleControlStateChanged;

        _timer.Stop();
        _timer.Dispose();

        if (_thresholdForm is not null && !_thresholdForm.IsDisposed)
        {
            _thresholdForm.Close();
            _thresholdForm.Dispose();
            _thresholdForm = null;
        }

        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();

        base.ExitThreadCore();
    }

    private void HandleControlStateChanged(object? sender, EventArgs e)
    {
        RefreshUi();
    }

    private void TogglePause()
    {
        _controlState.TogglePaused();
        RefreshUi();
    }

    private void OpenThresholdDialog()
    {
        if (_thresholdForm is null || _thresholdForm.IsDisposed)
        {
            _thresholdForm = new ThresholdForm(_controlState, _optionsMonitor);
            _thresholdForm.FormClosed += (_, _) => _thresholdForm = null;
            _thresholdForm.Show();
            return;
        }

        if (_thresholdForm.WindowState == FormWindowState.Minimized)
        {
            _thresholdForm.WindowState = FormWindowState.Normal;
        }

        _thresholdForm.BringToFront();
        _thresholdForm.Focus();
    }

    private void ResetThreshold()
    {
        _controlState.SetThresholdOverride(null);
        RefreshUi();
    }

    private void ExitRequested()
    {
        _hostLifetime.StopApplication();
        ExitThread();
    }

    private void RefreshUi()
    {
        var (paused, thresholdOverride, selectedDeviceId) = _controlState.GetSnapshot();
        var status = _runtimeStatus.GetSnapshot();
        var defaultThreshold = _optionsMonitor.CurrentValue.ActivePeakThreshold;
        var effectiveThreshold = status.UpdatedAt == DateTimeOffset.MinValue
            ? thresholdOverride ?? defaultThreshold
            : status.EffectiveThreshold;

        _pauseResumeItem.Text = paused ? "Resume monitoring" : "Pause monitoring";

        var thresholdText = thresholdOverride is null
            ? $"Threshold: {effectiveThreshold:0.000} (default)"
            : $"Threshold: {effectiveThreshold:0.000} (override)";
        var micSelectionText = selectedDeviceId is null ? "Mic: auto" : "Mic: selected";

        _resetThresholdItem.Enabled = thresholdOverride is not null;

        if (paused)
        {
            _statusItem.Text = $"Mic status: paused | {micSelectionText} | {thresholdText}";
            _notifyIcon.Text = "MicBlinker - Paused";
            return;
        }

        if (!status.DeviceAvailable)
        {
            _statusItem.Text = $"Mic status: unavailable | {micSelectionText} | {thresholdText}";
            _notifyIcon.Text = "MicBlinker - Mic unavailable";
            return;
        }

        var stateText = status.IsMicActive ? "ACTIVE" : "idle";
        _statusItem.Text = $"Mic status: {stateText} peak {status.Peak:0.000} | {micSelectionText} | {thresholdText}";
        _notifyIcon.Text = status.IsMicActive ? "MicBlinker - Mic ACTIVE" : "MicBlinker - Mic idle";
    }

    private void RebuildMicrophoneMenu()
    {
        var (_, _, selectedDeviceId) = _controlState.GetSnapshot();
        _microphonesMenu.DropDownItems.Clear();

        var autoItem = new ToolStripMenuItem("Auto (use default)")
        {
            Checked = selectedDeviceId is null
        };
        autoItem.Click += (_, _) =>
        {
            _controlState.SetSelectedDeviceId(null);
            RefreshUi();
        };
        _microphonesMenu.DropDownItems.Add(autoItem);
        _microphonesMenu.DropDownItems.Add(new ToolStripSeparator());

        IReadOnlyList<MicrophoneDeviceInfo> devices;
        try
        {
            devices = _deviceCatalog.GetCaptureDevices();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate microphones for tray menu.");
            _microphonesMenu.DropDownItems.Add(new ToolStripMenuItem("(Unable to enumerate microphones)")
            {
                Enabled = false
            });
            return;
        }

        if (devices.Count == 0)
        {
            _microphonesMenu.DropDownItems.Add(new ToolStripMenuItem("(No microphones found)")
            {
                Enabled = false
            });
            return;
        }

        foreach (var device in devices)
        {
            var stateLabel = device.State == DeviceState.Active ? "" : $" [{device.State}]";
            var defaultLabel = device.IsDefaultMultimedia || device.IsDefaultCommunications ? " (default)" : "";
            var item = new ToolStripMenuItem($"{device.Name}{defaultLabel}{stateLabel}")
            {
                Checked = string.Equals(selectedDeviceId, device.Id, StringComparison.Ordinal),
                Enabled = device.State == DeviceState.Active,
                Tag = device.Id
            };

            item.Click += (_, _) =>
            {
                _controlState.SetSelectedDeviceId((string?)item.Tag);
                RefreshUi();
            };

            _microphonesMenu.DropDownItems.Add(item);
        }
    }
}
