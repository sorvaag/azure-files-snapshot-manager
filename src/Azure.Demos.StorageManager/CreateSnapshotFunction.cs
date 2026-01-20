using Azure.Demos.StorageManager.Core.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Azure.Demos.StorageManager;

/// <summary>
/// Timer-triggered function that creates snapshots of configured Azure File Shares.
/// </summary>
public class CreateSnapshotFunction(
    ISnapshotManager snapshotManager,
    ISnapshotConfigurationProvider configurationProvider,
    ILogger<CreateSnapshotFunction> logger)
{

    /// <summary>
    /// Creates snapshots for all enabled file shares based on configuration.
    /// Default schedule: Every hour at minute 0.
    /// Override with app setting: SnapshotCreationSchedule
    /// </summary>
    [Function("CreateSnapshot")]
    public async Task RunAsync(
        [TimerTrigger("%SnapshotCreationSchedule%")] TimerInfo timer,
        CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Snapshot creation function triggered at: {TriggerTime}",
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
                "Processing {EnabledCount} enabled file shares out of {TotalCount} configured.",
                enabledShares.Count,
                config.FileShares.Count);

            var successCount = 0;
            var failureCount = 0;

            foreach (var fileShare in enabledShares)
            {
                try
                {
                    // Check if emergency cleanup is needed first
                    var currentCount = await snapshotManager.GetSnapshotCountAsync(fileShare, cancellationToken);

                    if (currentCount >= 0)
                    {
                        if (currentCount >= config.GlobalSettings.EmergencyCleanupThreshold)
                        {
                            logger.LogWarning(
                                "Emergency cleanup triggered for {StorageAccount}/{FileShare}. " +
                                "Current count: {CurrentCount}, Threshold: {Threshold}",
                                fileShare.StorageAccountName,
                                fileShare.FileShareName,
                                currentCount,
                                config.GlobalSettings.EmergencyCleanupThreshold);

                            var cleanupResult = await snapshotManager.EmergencyCleanupAsync(
                                fileShare,
                                config.GlobalSettings.MaxSnapshotsThreshold - 10, // Target 10 below threshold
                                cancellationToken);

                            logger.LogWarning(
                                "Emergency cleanup completed for {StorageAccount}/{FileShare}. " +
                                "Deleted: {DeletedCount}, Remaining: {RemainingCount}",
                                fileShare.StorageAccountName,
                                fileShare.FileShareName,
                                cleanupResult.SnapshotsDeleted,
                                cleanupResult.SnapshotCountAfter);
                        }
                    }
                    else
                    {
                        logger.LogWarning(
                            "Snapshot count unavailable for {StorageAccount}/{FileShare}. " +
                            "Skipping emergency cleanup check.",
                            fileShare.StorageAccountName,
                            fileShare.FileShareName);
                    }

                    // Create snapshot
                    var result = await snapshotManager.CreateSnapshotAsync(
                        fileShare,
                        config.GlobalSettings,
                        cancellationToken);

                    if (result.Success)
                    {
                        successCount++;
                        logger.LogInformation(
                            "Snapshot created successfully for {StorageAccount}/{FileShare}. " +
                            "SnapshotId: {SnapshotId}, TotalCount: {TotalCount}, Duration: {DurationMs}ms",
                            result.StorageAccountName,
                            result.FileShareName,
                            result.SnapshotId,
                            result.CurrentSnapshotCount,
                            result.DurationMs);
                    }
                    else
                    {
                        failureCount++;
                        logger.LogError(
                            "Failed to create snapshot for {StorageAccount}/{FileShare}. Error: {Error}",
                            result.StorageAccountName,
                            result.FileShareName,
                            result.ErrorMessage);
                    }
                }
                catch (Exception ex)
                {
                    failureCount++;
                    logger.LogError(
                        ex,
                        "Unexpected error creating snapshot for {StorageAccount}/{FileShare}",
                        fileShare.StorageAccountName,
                        fileShare.FileShareName);
                }
            }

            logger.LogInformation(
                "Snapshot creation completed. Success: {SuccessCount}, Failures: {FailureCount}",
                successCount,
                failureCount);

            if (timer.ScheduleStatus is not null)
            {
                logger.LogInformation(
                    "Next snapshot creation scheduled at: {NextSchedule}",
                    timer.ScheduleStatus.Next);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fatal error during snapshot creation function execution.");
            throw;
        }
    }
}
