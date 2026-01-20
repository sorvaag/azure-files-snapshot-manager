namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// GFS monthly retention tier with day and hour specification.
/// </summary>
public class GfsMonthlyRetentionTier : GfsRetentionTier
{
    /// <summary>
    /// Day of month (1-28) to retain monthly snapshots.
    /// </summary>
    public int RetainOnDayOfMonth { get; set; } = 1;

    /// <summary>
    /// Hour of day (0-23) to retain monthly snapshots.
    /// </summary>
    public int RetainAtHour { get; set; } = 0;
}
