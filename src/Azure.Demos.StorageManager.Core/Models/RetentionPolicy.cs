namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Retention policy configuration supporting multiple strategies.
/// </summary>
public class RetentionPolicy
{
    /// <summary>
    /// Type of retention policy: "gfs", "time-based", or "count-based".
    /// </summary>
    public string Type { get; set; } = "count-based";

    /// <summary>
    /// For count-based policy: maximum number of snapshots to retain.
    /// </summary>
    public int MaxSnapshots { get; set; } = 100;

    /// <summary>
    /// For time-based policy: hours to retain snapshots.
    /// </summary>
    public int RetentionHours { get; set; } = 168; // 7 days

    /// <summary>
    /// GFS hourly retention settings.
    /// </summary>
    public GfsRetentionTier? Hourly { get; set; }

    /// <summary>
    /// GFS daily retention settings.
    /// </summary>
    public GfsDailyRetentionTier? Daily { get; set; }

    /// <summary>
    /// GFS weekly retention settings.
    /// </summary>
    public GfsWeeklyRetentionTier? Weekly { get; set; }

    /// <summary>
    /// GFS monthly retention settings.
    /// </summary>
    public GfsMonthlyRetentionTier? Monthly { get; set; }
}
