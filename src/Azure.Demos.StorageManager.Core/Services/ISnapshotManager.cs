using Azure.Demos.StorageManager.Core.Models;

namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Interface for snapshot management operations.
/// </summary>
public interface ISnapshotManager
{
    /// <summary>
    /// Creates a snapshot of the specified file share.
    /// </summary>
    /// <param name="config">File share configuration.</param>
    /// <param name="globalSettings">Global settings for thresholds.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of the snapshot creation operation.</returns>
    Task<SnapshotResult> CreateSnapshotAsync(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the current snapshot count for a file share.
    /// </summary>
    /// <param name="config">File share configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of snapshots.</returns>
    Task<int> GetSnapshotCountAsync(
        FileShareConfiguration config,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all snapshots for a file share.
    /// </summary>
    /// <param name="config">File share configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of snapshot information.</returns>
    Task<IReadOnlyList<SnapshotInfo>> ListSnapshotsAsync(
        FileShareConfiguration config,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cleans up snapshots based on retention policy.
    /// </summary>
    /// <param name="config">File share configuration.</param>
    /// <param name="globalSettings">Global settings for minimum retention.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of the cleanup operation.</returns>
    Task<CleanupResult> CleanupSnapshotsAsync(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Performs emergency cleanup when approaching the 200 snapshot limit.
    /// </summary>
    /// <param name="config">File share configuration.</param>
    /// <param name="targetCount">Target snapshot count after cleanup.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of the cleanup operation.</returns>
    Task<CleanupResult> EmergencyCleanupAsync(
        FileShareConfiguration config,
        int targetCount,
        CancellationToken cancellationToken = default);
}
