namespace MicBlinker;

public sealed class RuntimeControlState
{
    private readonly object _gate = new();
    private bool _isPaused;
    private float? _thresholdOverride;
    private string? _selectedDeviceId;

    public bool IsPaused
    {
        get
        {
            lock (_gate)
            {
                return _isPaused;
            }
        }
    }

    public float? ThresholdOverride
    {
        get
        {
            lock (_gate)
            {
                return _thresholdOverride;
            }
        }
    }

    public string? SelectedDeviceId
    {
        get
        {
            lock (_gate)
            {
                return _selectedDeviceId;
            }
        }
    }

    public event EventHandler? Changed;

    public void SetPaused(bool isPaused)
    {
        var changed = false;

        lock (_gate)
        {
            if (_isPaused == isPaused)
            {
                return;
            }

            _isPaused = isPaused;
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void TogglePaused()
    {
        SetPaused(!IsPaused);
    }

    public void SetThresholdOverride(float? thresholdOverride)
    {
        float? normalized = thresholdOverride is null
            ? null
            : Math.Clamp(thresholdOverride.Value, 0f, 1f);

        var changed = false;

        lock (_gate)
        {
            if (_thresholdOverride == normalized)
            {
                return;
            }

            _thresholdOverride = normalized;
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public float GetEffectiveThreshold(float defaultThreshold)
    {
        lock (_gate)
        {
            return _thresholdOverride ?? defaultThreshold;
        }
    }

    public void SetSelectedDeviceId(string? selectedDeviceId)
    {
        var normalized = string.IsNullOrWhiteSpace(selectedDeviceId) ? null : selectedDeviceId.Trim();
        var changed = false;

        lock (_gate)
        {
            if (string.Equals(_selectedDeviceId, normalized, StringComparison.Ordinal))
            {
                return;
            }

            _selectedDeviceId = normalized;
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public (bool IsPaused, float? ThresholdOverride, string? SelectedDeviceId) GetSnapshot()
    {
        lock (_gate)
        {
            return (_isPaused, _thresholdOverride, _selectedDeviceId);
        }
    }
}
