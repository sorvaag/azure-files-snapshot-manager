using Azure.Demos.StorageManager.Core.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Azure.Demos.StorageManager;

/// <summary>
/// Timer-triggered function that cleans up snapshots based on retention policies.
/// </summary>
public class CleanupSnapshotFunction(
    ISnapshotManager snapshotManager,
    ISnapshotConfigurationProvider configurationProvider,
    ILogger<CleanupSnapshotFunction> logger)
{

    /// <summary>
    /// Cleans up snapshots for all enabled file shares based on retention policies.
    /// Default schedule: Daily at 2:00 AM UTC.
    /// Override with app setting: SnapshotCleanupSchedule
    /// </summary>
    [Function("CleanupSnapshots")]
    public async Task RunAsync(
        [TimerTrigger("%SnapshotCleanupSchedule%")] TimerInfo timer,
        CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Snapshot cleanup function triggered at: {TriggerTime}",
            DateTimeOffset.UtcNow);

        try
        {
            // Load configuration
            var config = await configurationProvider.LoadConfigurationAsync(cancellationToken);

            if (config.FileShares.Count == 0)
            {
                logger.LogWarning("No file shares configured for snapshot management.");
                return;
            }

            var enabledShares = config.FileShares.Where(fs => fs.Enabled).ToList();
            logger.LogInformation(
                "Processing cleanup for {EnabledCount} enabled file shares out of {TotalCount} configured.",
                enabledShares.Count,
                config.FileShares.Count);

            var totalDeleted = 0;
            var totalRetained = 0;
            var errorCount = 0;

            foreach (var fileShare in enabledShares)
            {
                try
                {
                    logger.LogInformation(
                        "Starting cleanup for {StorageAccount}/{FileShare} with {PolicyType} retention policy.",
                        fileShare.StorageAccountName,
                        fileShare.FileShareName,
                        fileShare.RetentionPolicy.Type);

                    var result = await snapshotManager.CleanupSnapshotsAsync(
                        fileShare,
                        config.GlobalSettings,
                        cancellationToken);

                    totalDeleted += result.SnapshotsDeleted;
                    totalRetained += result.SnapshotsRetained;

                    if (result.Success)
                    {
                        logger.LogInformation(
                            "Cleanup completed for {StorageAccount}/{FileShare}. " +
                            "Deleted: {Deleted}, Retained: {Retained}, Duration: {DurationMs}ms",
                            result.StorageAccountName,
                            result.FileShareName,
                            result.SnapshotsDeleted,
                            result.SnapshotsRetained,
                            result.DurationMs);
                    }
                    else
                    {
                        errorCount++;
                        logger.LogWarning(
                            "Cleanup completed with errors for {StorageAccount}/{FileShare}. " +
                            "Deleted: {Deleted}, Retained: {Retained}, Errors: {ErrorCount}",
                            result.StorageAccountName,
                            result.FileShareName,
                            result.SnapshotsDeleted,
                            result.SnapshotsRetained,
                            result.Errors.Count);

                        foreach (var error in result.Errors)
                        {
                            logger.LogWarning("Cleanup error: {Error}", error);
                        }
                    }

                    // Log warning if snapshot count is still high
                    if (result.SnapshotCountAfter >= config.GlobalSettings.MaxSnapshotsThreshold)
                    {
                        logger.LogWarning(
                            "Snapshot count still high for {StorageAccount}/{FileShare} after cleanup: {Count}. " +
                            "Consider adjusting retention policy.",
                            fileShare.StorageAccountName,
                            fileShare.FileShareName,
                            result.SnapshotCountAfter);
                    }
                }
                catch (Exception ex)
                {
                    errorCount++;
                    logger.LogError(
                        ex,
                        "Unexpected error during cleanup for {StorageAccount}/{FileShare}",
                        fileShare.StorageAccountName,
                        fileShare.FileShareName);
                }
            }

            logger.LogInformation(
                "Snapshot cleanup completed. Total deleted: {TotalDeleted}, Total retained: {TotalRetained}, Errors: {ErrorCount}",
                totalDeleted,
                totalRetained,
                errorCount);

            if (timer.ScheduleStatus is not null)
            {
                logger.LogInformation(
                    "Next snapshot cleanup scheduled at: {NextSchedule}",
                    timer.ScheduleStatus.Next);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fatal error during snapshot cleanup function execution.");
            throw;
        }
    }
}
