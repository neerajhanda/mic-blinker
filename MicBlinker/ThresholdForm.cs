using Microsoft.Extensions.Options;

namespace MicBlinker;

public sealed class ThresholdForm : Form
{
    private readonly RuntimeControlState _controlState;
    private readonly IOptionsMonitor<AppOptions> _optionsMonitor;

    private readonly TrackBar _trackBar;
    private readonly Label _valueLabel;
    private readonly Label _modeLabel;

    private bool _suppressEvents;

    public ThresholdForm(RuntimeControlState controlState, IOptionsMonitor<AppOptions> optionsMonitor)
    {
        _controlState = controlState;
        _optionsMonitor = optionsMonitor;

        Text = "Mic Threshold";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        Width = 360;
        Height = 190;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(12)
        };

        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _valueLabel = new Label
        {
            AutoSize = true,
            Text = "Threshold:"
        };

        _modeLabel = new Label
        {
            AutoSize = true,
            Text = ""
        };

        _trackBar = new TrackBar
        {
            Dock = DockStyle.Top,
            Minimum = 0,
            Maximum = 100,
            TickFrequency = 5,
            LargeChange = 5,
            SmallChange = 1
        };
        _trackBar.Scroll += (_, _) => HandleTrackBarChanged();

        var buttonRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            WrapContents = false
        };

        var useDefaultButton = new Button
        {
            Text = "Use Default",
            AutoSize = true
        };
        useDefaultButton.Click += (_, _) => ResetToDefault();

        var closeButton = new Button
        {
            Text = "Close",
            AutoSize = true
        };
        closeButton.Click += (_, _) => Close();

        buttonRow.Controls.Add(useDefaultButton);
        buttonRow.Controls.Add(closeButton);

        layout.Controls.Add(_valueLabel, 0, 0);
        layout.Controls.Add(_modeLabel, 0, 1);
        layout.Controls.Add(_trackBar, 0, 2);
        layout.Controls.Add(buttonRow, 0, 4);

        Controls.Add(layout);

        LoadFromState();
    }

    private void LoadFromState()
    {
        var (_, thresholdOverride, _) = _controlState.GetSnapshot();
        var defaultThreshold = _optionsMonitor.CurrentValue.ActivePeakThreshold;
        var threshold = thresholdOverride ?? defaultThreshold;

        SetTrackBarValue(threshold);
        UpdateLabels(threshold, thresholdOverride is not null, defaultThreshold);
    }

    private void HandleTrackBarChanged()
    {
        if (_suppressEvents)
        {
            return;
        }

        var threshold = ToThreshold(_trackBar.Value);
        _controlState.SetThresholdOverride(threshold);

        var defaultThreshold = _optionsMonitor.CurrentValue.ActivePeakThreshold;
        UpdateLabels(threshold, true, defaultThreshold);
    }

    private void ResetToDefault()
    {
        var defaultThreshold = _optionsMonitor.CurrentValue.ActivePeakThreshold;
        _controlState.SetThresholdOverride(null);
        SetTrackBarValue(defaultThreshold);
        UpdateLabels(defaultThreshold, false, defaultThreshold);
    }

    private void SetTrackBarValue(float threshold)
    {
        var value = (int)Math.Round(Math.Clamp(threshold, 0f, 1f) * 100, MidpointRounding.AwayFromZero);

        _suppressEvents = true;
        _trackBar.Value = Math.Clamp(value, _trackBar.Minimum, _trackBar.Maximum);
        _suppressEvents = false;
    }

    private void UpdateLabels(float effectiveThreshold, bool overrideEnabled, float defaultThreshold)
    {
        _valueLabel.Text = $"Threshold: {effectiveThreshold:0.000}";
        _modeLabel.Text = overrideEnabled
            ? $"Mode: Override (default {defaultThreshold:0.000})"
            : "Mode: Using appsettings default";
    }

    private static float ToThreshold(int trackBarValue)
    {
        return trackBarValue / 100f;
    }
}
