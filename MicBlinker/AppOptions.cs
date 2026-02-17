using System.ComponentModel.DataAnnotations;

namespace MicBlinker;

public sealed class AppOptions
{
    public const string SectionName = "MicBlinker";

    [Range(10, 5_000)]
    public int PollIntervalMs { get; set; } = 120;

    [Range(50, 5_000)]
    public int BlinkIntervalMs { get; set; } = 320;

    [Range(0.0, 1.0)]
    public float ActivePeakThreshold { get; set; } = 0.03f;

    public bool RequireActiveSession { get; set; } = true;

    public bool UseCommunicationsRole { get; set; } = false;

    [Range(0, 255)]
    public int Red { get; set; } = 255;

    [Range(0, 255)]
    public int Green { get; set; } = 0;

    [Range(0, 255)]
    public int Blue { get; set; } = 0;
}
