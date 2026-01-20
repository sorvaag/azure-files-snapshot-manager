namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// GFS weekly retention tier with day and hour specification.
/// </summary>
public class GfsWeeklyRetentionTier : GfsRetentionTier
{
    /// <summary>
    /// Day of week to retain weekly snapshots.
    /// </summary>
    public DayOfWeek RetainOnDayOfWeek { get; set; } = DayOfWeek.Sunday;

    /// <summary>
    /// Hour of day (0-23) to retain weekly snapshots.
    /// </summary>
    public int RetainAtHour { get; set; } = 0;
}
