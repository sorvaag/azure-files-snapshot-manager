namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Information about an existing snapshot.
/// </summary>
public class SnapshotInfo
{
    /// <summary>
    /// Snapshot timestamp identifier.
    /// </summary>
    public required string SnapshotTime { get; set; }

    /// <summary>
    /// When the snapshot was created.
    /// </summary>
    public DateTimeOffset CreatedOn { get; set; }

    /// <summary>
    /// Metadata associated with the snapshot.
    /// </summary>
    public Dictionary<string, string> Metadata { get; set; } = [];

    /// <summary>
    /// ETag for the snapshot.
    /// </summary>
    public string? ETag { get; set; }
}
