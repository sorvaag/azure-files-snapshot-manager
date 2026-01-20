namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// GFS daily retention tier with hour specification.
/// </summary>
public class GfsDailyRetentionTier : GfsRetentionTier
{
    /// <summary>
    /// Hour of day (0-23) to retain daily snapshots.
    /// </summary>
    public int RetainAtHour { get; set; } = 0;
}
