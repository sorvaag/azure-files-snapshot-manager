namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Result of a snapshot creation operation.
/// </summary>
public class SnapshotResult
{
    /// <summary>
    /// Whether the operation was successful.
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
    /// Snapshot identifier (timestamp).
    /// </summary>
    public string? SnapshotId { get; set; }

    /// <summary>
    /// When the snapshot was created.
    /// </summary>
    public DateTimeOffset? CreatedOn { get; set; }

    /// <summary>
    /// Error message if the operation failed.
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Exception details if the operation failed.
    /// </summary>
    public Exception? Exception { get; set; }

    /// <summary>
    /// Total number of snapshots after this operation.
    /// </summary>
    public int CurrentSnapshotCount { get; set; }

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
    public static SnapshotResult Succeeded(
        string storageAccountName,
        string fileShareName,
        string snapshotId,
        DateTimeOffset createdOn,
        int currentSnapshotCount,
        long durationMs)
    {
        return new SnapshotResult
        {
            Success = true,
            StorageAccountName = storageAccountName,
            FileShareName = fileShareName,
            SnapshotId = snapshotId,
            CreatedOn = createdOn,
            CurrentSnapshotCount = currentSnapshotCount,
            DurationMs = durationMs
        };
    }

    /// <summary>
    /// Creates a failed result.
    /// </summary>
    public static SnapshotResult Failed(
        string storageAccountName,
        string fileShareName,
        string errorMessage,
        Exception? exception = null,
        long durationMs = 0)
    {
        return new SnapshotResult
        {
            Success = false,
            StorageAccountName = storageAccountName,
            FileShareName = fileShareName,
            ErrorMessage = errorMessage,
            Exception = exception,
            DurationMs = durationMs
        };
    }
}
