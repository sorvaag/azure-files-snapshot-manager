namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Base GFS retention tier configuration.
/// </summary>
public class GfsRetentionTier
{
    /// <summary>
    /// Whether this tier is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Number of snapshots to retain in this tier.
    /// </summary>
    public int RetainCount { get; set; }
}
