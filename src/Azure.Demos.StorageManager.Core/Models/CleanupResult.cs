namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Result of a cleanup operation.
/// </summary>
public class CleanupResult
{
    /// <summary>
    /// Whether the operation was successful overall.
    /// </summary>
    public bool Success { get; set; }

    /// <summary>
    /// Storage account name.
    /// </summary>
    public required string StorageAccountName { get; set; }

    /// <summary>
    /// File share name.
    /// </summary>
    public required string FileShareName { get; set; }

    /// <summary>
    /// Number of snapshots deleted.
    /// </summary>
    public int SnapshotsDeleted { get; set; }

    /// <summary>
    /// Number of snapshots retained.
    /// </summary>
    public int SnapshotsRetained { get; set; }

    /// <summary>
    /// Snapshot count before cleanup.
    /// </summary>
    public int SnapshotCountBefore { get; set; }

    /// <summary>
    /// Snapshot count after cleanup.
    /// </summary>
    public int SnapshotCountAfter { get; set; }

    /// <summary>
    /// List of deleted snapshot timestamps.
    /// </summary>
    public List<string> DeletedSnapshots { get; set; } = [];

    /// <summary>
    /// List of any errors that occurred during deletion.
    /// </summary>
    public List<string> Errors { get; set; } = [];

    /// <summary>
    /// Duration of the operation in milliseconds.
    /// </summary>
    public long DurationMs { get; set; }

    /// <summary>
    /// Configuration ID for tracking.
    /// </summary>
    public string ConfigurationId => $"{StorageAccountName}/{FileShareName}";

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    public static CleanupResult Succeeded(
        string storageAccountName,
        string fileShareName,
        int snapshotsDeleted,
        int snapshotsRetained,
        int snapshotCountBefore,
        int snapshotCountAfter,
        List<string> deletedSnapshots,
        long durationMs)
    {
        return new CleanupResult
        {
            Success = true,
            StorageAccountName = storageAccountName,
            FileShareName = fileShareName,
            SnapshotsDeleted = snapshotsDeleted,
            SnapshotsRetained = snapshotsRetained,
            SnapshotCountBefore = snapshotCountBefore,
            SnapshotCountAfter = snapshotCountAfter,
            DeletedSnapshots = deletedSnapshots,
            DurationMs = durationMs
        };
    }

    /// <summary>
    /// Creates a partial success result (some deletions failed).
    /// </summary>
    public static CleanupResult PartialSuccess(
        string storageAccountName,
        string fileShareName,
        int snapshotsDeleted,
        int snapshotsRetained,
        int snapshotCountBefore,
        int snapshotCountAfter,
        List<string> deletedSnapshots,
        List<string> errors,
        long durationMs)
    {
        return new CleanupResult
        {
            Success = false,
            StorageAccountName = storageAccountName,
            FileShareName = fileShareName,
            SnapshotsDeleted = snapshotsDeleted,
            SnapshotsRetained = snapshotsRetained,
            SnapshotCountBefore = snapshotCountBefore,
            SnapshotCountAfter = snapshotCountAfter,
            DeletedSnapshots = deletedSnapshots,
            Errors = errors,
            DurationMs = durationMs
        };
    }
}
