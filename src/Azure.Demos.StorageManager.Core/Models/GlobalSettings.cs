namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Global settings that apply to all file shares.
/// </summary>
public class GlobalSettings
{
    /// <summary>
    /// Maximum snapshot count before triggering warnings. Default: 190.
    /// Azure hard limit is 200.
    /// </summary>
    public int MaxSnapshotsThreshold { get; set; } = 190;

    /// <summary>
    /// Minimum number of snapshots to always retain. Default: 24.
    /// </summary>
    public int MinRetainedSnapshots { get; set; } = 24;

    /// <summary>
    /// Threshold that triggers emergency cleanup. Default: 195.
    /// </summary>
    public int EmergencyCleanupThreshold { get; set; } = 195;

    /// <summary>
    /// Enable telemetry and metrics reporting.
    /// </summary>
    public bool EnableTelemetry { get; set; } = true;

    /// <summary>
    /// Retry policy configuration.
    /// </summary>
    public RetryPolicySettings RetryPolicy { get; set; } = new();
}
