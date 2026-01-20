using Azure.Demos.StorageManager.Core.Models;
using Azure.Demos.StorageManager.Core.Policies;
using Azure.Storage.Files.Shares.Models;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Manages Azure File Share snapshots including creation, listing, and cleanup.
/// </summary>
public class SnapshotManager : ISnapshotManager
{
    private const int AzureMaxSnapshots = 200;
    private const string CreatedByMetadataKey = "CreatedBy";
    private const string CreatedByMetadataValue = "AzureFileShareSnapshotManager";
    private const string CreatedAtMetadataKey = "CreatedAtUtc";

    private readonly IFileShareClientFactory _clientFactory;
    private readonly IRetentionPolicyEvaluator _retentionPolicyEvaluator;
    private readonly ILogger<SnapshotManager> _logger;

    public SnapshotManager(
        IFileShareClientFactory clientFactory,
        IRetentionPolicyEvaluator retentionPolicyEvaluator,
        ILogger<SnapshotManager> logger)
    {
        _clientFactory = clientFactory;
        _retentionPolicyEvaluator = retentionPolicyEvaluator;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<SnapshotResult> CreateSnapshotAsync(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            _logger.LogInformation(
                "Creating snapshot for {StorageAccount}/{FileShare}",
                config.StorageAccountName,
                config.FileShareName);

            // Check current snapshot count first (may be unavailable with OAuth)
            var currentCount = await GetSnapshotCountAsync(config, cancellationToken);

            if (currentCount >= 0)
            {
                if (currentCount >= AzureMaxSnapshots)
                {
                    _logger.LogError(
                        "Cannot create snapshot for {StorageAccount}/{FileShare}. " +
                        "Maximum snapshot limit ({MaxLimit}) reached. Current count: {CurrentCount}",
                        config.StorageAccountName,
                        config.FileShareName,
                        AzureMaxSnapshots,
                        currentCount);

                    return SnapshotResult.Failed(
                        config.StorageAccountName,
                        config.FileShareName,
                        $"Maximum snapshot limit ({AzureMaxSnapshots}) reached. Current count: {currentCount}",
                        durationMs: stopwatch.ElapsedMilliseconds);
                }

                if (currentCount >= globalSettings.MaxSnapshotsThreshold)
                {
                    _logger.LogWarning(
                        "Snapshot count {CurrentCount} is at or above threshold {Threshold} for {StorageAccount}/{FileShare}. " +
                        "Consider running cleanup.",
                        currentCount,
                        globalSettings.MaxSnapshotsThreshold,
                        config.StorageAccountName,
                        config.FileShareName);
                }
            }
            else
            {
                _logger.LogWarning(
                    "Snapshot count unavailable for {StorageAccount}/{FileShare} due to authorization limitations. " +
                    "Continuing with snapshot creation without count checks.",
                    config.StorageAccountName,
                    config.FileShareName);
            }

            var shareClient = _clientFactory.CreateShareClient(
                config.StorageAccountName,
                config.FileShareName);

            // Prepare metadata
            var metadata = new Dictionary<string, string>(config.SnapshotMetadata)
            {
                [CreatedByMetadataKey] = CreatedByMetadataValue,
                [CreatedAtMetadataKey] = DateTimeOffset.UtcNow.ToString("O")
            };

            // Create the snapshot
            var response = await shareClient.CreateSnapshotAsync(metadata, cancellationToken);
            var snapshotInfo = response.Value;

            stopwatch.Stop();

            var updatedCount = currentCount >= 0 ? currentCount + 1 : -1;

            if (updatedCount >= 0)
            {
                _logger.LogInformation(
                    "Successfully created snapshot for {StorageAccount}/{FileShare}. " +
                    "SnapshotId: {SnapshotId}, Duration: {DurationMs}ms, TotalCount: {TotalCount}",
                    config.StorageAccountName,
                    config.FileShareName,
                    snapshotInfo.Snapshot,
                    stopwatch.ElapsedMilliseconds,
                    updatedCount);
            }
            else
            {
                _logger.LogInformation(
                    "Successfully created snapshot for {StorageAccount}/{FileShare}. " +
                    "SnapshotId: {SnapshotId}, Duration: {DurationMs}ms, TotalCount: unknown",
                    config.StorageAccountName,
                    config.FileShareName,
                    snapshotInfo.Snapshot,
                    stopwatch.ElapsedMilliseconds);
            }

            return SnapshotResult.Succeeded(
                config.StorageAccountName,
                config.FileShareName,
                snapshotInfo.Snapshot,
                snapshotInfo.LastModified,
                updatedCount,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();

            _logger.LogError(
                ex,
                "Failed to create snapshot for {StorageAccount}/{FileShare}. Duration: {DurationMs}ms",
                config.StorageAccountName,
                config.FileShareName,
                stopwatch.ElapsedMilliseconds);

            return SnapshotResult.Failed(
                config.StorageAccountName,
                config.FileShareName,
                ex.Message,
                ex,
                stopwatch.ElapsedMilliseconds);
        }
    }

    /// <inheritdoc />
    public async Task<int> GetSnapshotCountAsync(
        FileShareConfiguration config,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var snapshots = await ListSnapshotsAsync(config, cancellationToken);
            return snapshots.Count;
        }
        catch (RequestFailedException ex) when (IsAuthorizationMismatch(ex))
        {
            _logger.LogWarning(
                ex,
                "Insufficient permissions to list snapshots for {StorageAccount}/{FileShare}. " +
                "Returning unknown snapshot count.",
                config.StorageAccountName,
                config.FileShareName);

            return -1;
        }
    }

    private static bool IsAuthorizationMismatch(RequestFailedException ex)
        => ex.Status == 403 || string.Equals(ex.ErrorCode, "AuthorizationPermissionMismatch", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SnapshotInfo>> ListSnapshotsAsync(
        FileShareConfiguration config,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug(
            "Listing snapshots for {StorageAccount}/{FileShare}",
            config.StorageAccountName,
            config.FileShareName);

        var serviceClient = _clientFactory.CreateShareServiceClient(config.StorageAccountName);
        var snapshots = new List<SnapshotInfo>();

        await foreach (var shareItem in serviceClient.GetSharesAsync(
            ShareTraits.Metadata,
            ShareStates.Snapshots,
            config.FileShareName,
            cancellationToken))
        {
            // Filter to only this file share and only snapshots
            if (shareItem.Name == config.FileShareName && !string.IsNullOrEmpty(shareItem.Snapshot))
            {
                var snapshotInfo = new SnapshotInfo
                {
                    SnapshotTime = shareItem.Snapshot,
                    CreatedOn = DateTimeOffset.Parse(shareItem.Snapshot),
                    Metadata = shareItem.Properties?.Metadata?.ToDictionary(kvp => kvp.Key, kvp => kvp.Value)
                               ?? []
                };

                snapshots.Add(snapshotInfo);
            }
        }

        _logger.LogDebug(
            "Found {Count} snapshots for {StorageAccount}/{FileShare}",
            snapshots.Count,
            config.StorageAccountName,
            config.FileShareName);

        return snapshots.OrderByDescending(s => s.CreatedOn).ToList();
    }

    /// <inheritdoc />
    public async Task<CleanupResult> CleanupSnapshotsAsync(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            _logger.LogInformation(
                "Starting cleanup for {StorageAccount}/{FileShare} using {PolicyType} retention policy",
                config.StorageAccountName,
                config.FileShareName,
                config.RetentionPolicy.Type);

            // Get current snapshots
            var snapshots = await ListSnapshotsAsync(config, cancellationToken);
            var snapshotCountBefore = snapshots.Count;

            if (snapshotCountBefore == 0)
            {
                _logger.LogInformation(
                    "No snapshots found for {StorageAccount}/{FileShare}. Nothing to clean up.",
                    config.StorageAccountName,
                    config.FileShareName);

                return CleanupResult.Succeeded(
                    config.StorageAccountName,
                    config.FileShareName,
                    0, 0, 0, 0, [], stopwatch.ElapsedMilliseconds);
            }

            // Evaluate retention policy to determine which snapshots to delete
            var snapshotsToDelete = _retentionPolicyEvaluator.EvaluateRetentionPolicy(
                snapshots,
                config.RetentionPolicy,
                globalSettings.MinRetainedSnapshots);

            // Log detailed retention policy evaluation
            LogRetentionPolicyEvaluation(
                config,
                globalSettings,
                snapshots,
                snapshotsToDelete);

            if (snapshotsToDelete.Count == 0)
            {
                _logger.LogInformation(
                    "No snapshots to delete for {StorageAccount}/{FileShare} based on retention policy.",
                    config.StorageAccountName,
                    config.FileShareName);

                return CleanupResult.Succeeded(
                    config.StorageAccountName,
                    config.FileShareName,
                    0,
                    snapshotCountBefore,
                    snapshotCountBefore,
                    snapshotCountBefore,
                    [],
                    stopwatch.ElapsedMilliseconds);
            }

            // Delete snapshots
            var deletedSnapshots = new List<string>();
            var errors = new List<string>();

            var shareClient = _clientFactory.CreateShareClient(
                config.StorageAccountName,
                config.FileShareName);

            foreach (var snapshot in snapshotsToDelete)
            {
                try
                {
                    var snapshotClient = shareClient.WithSnapshot(snapshot.SnapshotTime);
                    _ = await snapshotClient.DeleteAsync(cancellationToken: cancellationToken);

                    deletedSnapshots.Add(snapshot.SnapshotTime);

                    _logger.LogDebug(
                        "Deleted snapshot {SnapshotTime} for {StorageAccount}/{FileShare}",
                        snapshot.SnapshotTime,
                        config.StorageAccountName,
                        config.FileShareName);
                }
                catch (Exception ex)
                {
                    var error = $"Failed to delete snapshot {snapshot.SnapshotTime}: {ex.Message}";
                    errors.Add(error);

                    _logger.LogWarning(
                        ex,
                        "Failed to delete snapshot {SnapshotTime} for {StorageAccount}/{FileShare}",
                        snapshot.SnapshotTime,
                        config.StorageAccountName,
                        config.FileShareName);
                }
            }

            stopwatch.Stop();
            var snapshotCountAfter = snapshotCountBefore - deletedSnapshots.Count;

            _logger.LogInformation(
                "Cleanup completed for {StorageAccount}/{FileShare}. " +
                "Deleted: {DeletedCount}, Retained: {RetainedCount}, Errors: {ErrorCount}, Duration: {DurationMs}ms",
                config.StorageAccountName,
                config.FileShareName,
                deletedSnapshots.Count,
                snapshotCountAfter,
                errors.Count,
                stopwatch.ElapsedMilliseconds);

            if (errors.Count > 0)
            {
                return CleanupResult.PartialSuccess(
                    config.StorageAccountName,
                    config.FileShareName,
                    deletedSnapshots.Count,
                    snapshotCountAfter,
                    snapshotCountBefore,
                    snapshotCountAfter,
                    deletedSnapshots,
                    errors,
                    stopwatch.ElapsedMilliseconds);
            }

            return CleanupResult.Succeeded(
                config.StorageAccountName,
                config.FileShareName,
                deletedSnapshots.Count,
                snapshotCountAfter,
                snapshotCountBefore,
                snapshotCountAfter,
                deletedSnapshots,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();

            _logger.LogError(
                ex,
                "Failed to cleanup snapshots for {StorageAccount}/{FileShare}. Duration: {DurationMs}ms",
                config.StorageAccountName,
                config.FileShareName,
                stopwatch.ElapsedMilliseconds);

            return CleanupResult.PartialSuccess(
                config.StorageAccountName,
                config.FileShareName,
                0, 0, 0, 0,
                [],
                [ex.Message],
                stopwatch.ElapsedMilliseconds);
        }
    }

    /// <inheritdoc />
    public async Task<CleanupResult> EmergencyCleanupAsync(
        FileShareConfiguration config,
        int targetCount,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        _logger.LogWarning(
            "Starting EMERGENCY cleanup for {StorageAccount}/{FileShare}. Target count: {TargetCount}",
            config.StorageAccountName,
            config.FileShareName,
            targetCount);

        try
        {
            var snapshots = await ListSnapshotsAsync(config, cancellationToken);
            var snapshotCountBefore = snapshots.Count;

            if (snapshotCountBefore <= targetCount)
            {
                _logger.LogInformation(
                    "Emergency cleanup not needed for {StorageAccount}/{FileShare}. " +
                    "Current count ({CurrentCount}) is at or below target ({TargetCount}).",
                    config.StorageAccountName,
                    config.FileShareName,
                    snapshotCountBefore,
                    targetCount);

                return CleanupResult.Succeeded(
                    config.StorageAccountName,
                    config.FileShareName,
                    0,
                    snapshotCountBefore,
                    snapshotCountBefore,
                    snapshotCountBefore,
                    [],
                    stopwatch.ElapsedMilliseconds);
            }

            // Delete oldest snapshots until we reach target
            var snapshotsToDelete = snapshots
                .OrderBy(s => s.CreatedOn)
                .Take(snapshotCountBefore - targetCount)
                .ToList();

            var deletedSnapshots = new List<string>();
            var errors = new List<string>();

            var shareClient = _clientFactory.CreateShareClient(
                config.StorageAccountName,
                config.FileShareName);

            foreach (var snapshot in snapshotsToDelete)
            {
                try
                {
                    var snapshotClient = shareClient.WithSnapshot(snapshot.SnapshotTime);
                    _ = await snapshotClient.DeleteAsync(cancellationToken: cancellationToken);

                    deletedSnapshots.Add(snapshot.SnapshotTime);

                    _logger.LogInformation(
                        "Emergency deleted snapshot {SnapshotTime} (age: {Age}) for {StorageAccount}/{FileShare}",
                        snapshot.SnapshotTime,
                        DateTimeOffset.UtcNow - snapshot.CreatedOn,
                        config.StorageAccountName,
                        config.FileShareName);
                }
                catch (Exception ex)
                {
                    errors.Add($"Failed to delete snapshot {snapshot.SnapshotTime}: {ex.Message}");

                    _logger.LogError(
                        ex,
                        "Emergency cleanup failed to delete snapshot {SnapshotTime} for {StorageAccount}/{FileShare}",
                        snapshot.SnapshotTime,
                        config.StorageAccountName,
                        config.FileShareName);
                }
            }

            stopwatch.Stop();
            var snapshotCountAfter = snapshotCountBefore - deletedSnapshots.Count;

            _logger.LogWarning(
                "Emergency cleanup completed for {StorageAccount}/{FileShare}. " +
                "Deleted: {DeletedCount}, Remaining: {RemainingCount}, Errors: {ErrorCount}, Duration: {DurationMs}ms",
                config.StorageAccountName,
                config.FileShareName,
                deletedSnapshots.Count,
                snapshotCountAfter,
                errors.Count,
                stopwatch.ElapsedMilliseconds);

            if (errors.Count > 0)
            {
                return CleanupResult.PartialSuccess(
                    config.StorageAccountName,
                    config.FileShareName,
                    deletedSnapshots.Count,
                    snapshotCountAfter,
                    snapshotCountBefore,
                    snapshotCountAfter,
                    deletedSnapshots,
                    errors,
                    stopwatch.ElapsedMilliseconds);
            }

            return CleanupResult.Succeeded(
                config.StorageAccountName,
                config.FileShareName,
                deletedSnapshots.Count,
                snapshotCountAfter,
                snapshotCountBefore,
                snapshotCountAfter,
                deletedSnapshots,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();

            _logger.LogError(
                ex,
                "Emergency cleanup failed for {StorageAccount}/{FileShare}. Duration: {DurationMs}ms",
                config.StorageAccountName,
                config.FileShareName,
                stopwatch.ElapsedMilliseconds);

            return CleanupResult.PartialSuccess(
                config.StorageAccountName,
                config.FileShareName,
                0, 0, 0, 0,
                [],
                [ex.Message],
                stopwatch.ElapsedMilliseconds);
        }
    }

    /// <summary>
    /// Logs detailed information about retention policy evaluation.
    /// </summary>
    private void LogRetentionPolicyEvaluation(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        IReadOnlyList<SnapshotInfo> allSnapshots,
        IReadOnlyList<SnapshotInfo> snapshotsToDelete)
    {
        var snapshotsToRetain = allSnapshots.Count - snapshotsToDelete.Count;
        var policyType = config.RetentionPolicy.Type.ToLowerInvariant();

        _logger.LogInformation(
            "Retention Policy Evaluation for {StorageAccount}/{FileShare}:",
            config.StorageAccountName,
            config.FileShareName);

        _logger.LogInformation(
            "  Policy Type: {PolicyType}",
            config.RetentionPolicy.Type);

        _logger.LogInformation(
            "  Current Snapshot Count: {CurrentCount}",
            allSnapshots.Count);

        _logger.LogInformation(
            "  Snapshots to Delete: {DeleteCount}",
            snapshotsToDelete.Count);

        _logger.LogInformation(
            "  Snapshots to Retain: {RetainCount}",
            snapshotsToRetain);

        switch (policyType)
        {
            case "count-based":
                LogCountBasedPolicyDetails(config, globalSettings, allSnapshots.Count, snapshotsToRetain);
                break;

            case "time-based":
                LogTimeBasedPolicyDetails(config, globalSettings, allSnapshots.Count, snapshotsToRetain);
                break;

            case "gfs":
                LogGfsPolicyDetails(config, globalSettings, allSnapshots, snapshotsToRetain);
                break;

            default:
                _logger.LogWarning("  Unknown policy type, using count-based defaults");
                LogCountBasedPolicyDetails(config, globalSettings, allSnapshots.Count, snapshotsToRetain);
                break;
        }

        // Log system-wide overrides
        if (snapshotsToRetain < globalSettings.MinRetainedSnapshots)
        {
            _logger.LogWarning(
                "  ⚠️  System Override Applied: Minimum retention ({MinRetained}) enforced. " +
                "Policy would have retained only {PolicyRetain} snapshots.",
                globalSettings.MinRetainedSnapshots,
                snapshotsToRetain);
        }
    }

    private void LogCountBasedPolicyDetails(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        int currentCount,
        int actualRetainCount)
    {
        var expectedRetention = config.RetentionPolicy.MaxSnapshots;

        _logger.LogInformation(
            "  Count-Based Policy Details:");

        _logger.LogInformation(
            "    Expected Retention: {ExpectedRetention} snapshots",
            expectedRetention);

        _logger.LogInformation(
            "    Actual Retention: {ActualRetention} snapshots",
            actualRetainCount);

        if (actualRetainCount > expectedRetention)
        {
            _logger.LogInformation(
                "    Reason: System minimum retention ({MinRetained}) is higher than policy ({Expected})",
                globalSettings.MinRetainedSnapshots,
                expectedRetention);
        }

        if (currentCount <= expectedRetention)
        {
            _logger.LogInformation(
                "    Status: ✓ Snapshot count ({CurrentCount}) is within policy limit ({Limit})",
                currentCount,
                expectedRetention);
        }
        else
        {
            _logger.LogInformation(
                "    Status: Cleanup needed - {Excess} snapshots exceed policy limit",
                currentCount - expectedRetention);
        }
    }

    private void LogTimeBasedPolicyDetails(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        int currentCount,
        int actualRetainCount)
    {
        var retentionHours = config.RetentionPolicy.RetentionHours;
        var cutoffTime = DateTimeOffset.UtcNow.AddHours(-retentionHours);

        _logger.LogInformation(
            "  Time-Based Policy Details:");

        _logger.LogInformation(
            "    Retention Period: {RetentionHours} hours ({Days} days)",
            retentionHours,
            Math.Round(retentionHours / 24.0, 1));

        _logger.LogInformation(
            "    Cutoff Time: {CutoffTime:yyyy-MM-dd HH:mm:ss} UTC",
            cutoffTime);

        _logger.LogInformation(
            "    Snapshots Within Period: {ActualRetention}",
            actualRetainCount);

        if (actualRetainCount < globalSettings.MinRetainedSnapshots)
        {
            _logger.LogInformation(
                "    Override: Retaining minimum {MinRetained} snapshots (policy would keep {PolicyRetain})",
                globalSettings.MinRetainedSnapshots,
                actualRetainCount);
        }
    }

    private void LogGfsPolicyDetails(
        FileShareConfiguration config,
        GlobalSettings globalSettings,
        IReadOnlyList<SnapshotInfo> allSnapshots,
        int totalRetainCount)
    {
        var policy = config.RetentionPolicy;
        var now = DateTimeOffset.UtcNow;

        _logger.LogInformation(
            "  GFS (Grandfather-Father-Son) Policy Details:");

        // Hourly tier
        if (policy.Hourly?.Enabled == true)
        {
            var hourlySnapshots = GetHourlySnapshotsForLogging(allSnapshots, policy.Hourly.RetainCount);
            _logger.LogInformation(
                "    📅 Hourly Tier:");
            _logger.LogInformation(
                "      Configured Retention: {ConfiguredCount} most recent hourly snapshots",
                policy.Hourly.RetainCount);
            _logger.LogInformation(
                "      Snapshots in This Tier: {ActualCount}",
                hourlySnapshots.Count);
            if (hourlySnapshots.Count > 0)
            {
                var oldest = hourlySnapshots.OrderBy(s => s.CreatedOn).First();
                var newest = hourlySnapshots.OrderByDescending(s => s.CreatedOn).First();
                _logger.LogInformation(
                    "      Age Range: {MinAge} to {MaxAge}",
                    FormatAge(now - newest.CreatedOn),
                    FormatAge(now - oldest.CreatedOn));
            }
        }
        else
        {
            _logger.LogInformation(
                "    📅 Hourly Tier: Disabled");
        }

        // Daily tier
        if (policy.Daily?.Enabled == true)
        {
            var dailySnapshots = GetDailySnapshotsForLogging(allSnapshots, policy.Daily);
            _logger.LogInformation(
                "    📅 Daily Tier:");
            _logger.LogInformation(
                "      Configured Retention: {ConfiguredCount} days at hour {Hour}",
                policy.Daily.RetainCount,
                policy.Daily.RetainAtHour);
            _logger.LogInformation(
                "      Snapshots in This Tier: {ActualCount}",
                dailySnapshots.Count);
            if (dailySnapshots.Count > 0)
            {
                var oldest = dailySnapshots.OrderBy(s => s.CreatedOn).First();
                var newest = dailySnapshots.OrderByDescending(s => s.CreatedOn).First();
                _logger.LogInformation(
                    "      Age Range: {MinAge} to {MaxAge}",
                    FormatAge(now - newest.CreatedOn),
                    FormatAge(now - oldest.CreatedOn));
            }
        }
        else
        {
            _logger.LogInformation(
                "    📅 Daily Tier: Disabled");
        }

        // Weekly tier
        if (policy.Weekly?.Enabled == true)
        {
            var weeklySnapshots = GetWeeklySnapshotsForLogging(allSnapshots, policy.Weekly);
            _logger.LogInformation(
                "    📅 Weekly Tier:");
            _logger.LogInformation(
                "      Configured Retention: {ConfiguredCount} weeks on {DayOfWeek} at hour {Hour}",
                policy.Weekly.RetainCount,
                policy.Weekly.RetainOnDayOfWeek,
                policy.Weekly.RetainAtHour);
            _logger.LogInformation(
                "      Snapshots in This Tier: {ActualCount}",
                weeklySnapshots.Count);
            if (weeklySnapshots.Count > 0)
            {
                var oldest = weeklySnapshots.OrderBy(s => s.CreatedOn).First();
                var newest = weeklySnapshots.OrderByDescending(s => s.CreatedOn).First();
                _logger.LogInformation(
                    "      Age Range: {MinAge} to {MaxAge}",
                    FormatAge(now - newest.CreatedOn),
                    FormatAge(now - oldest.CreatedOn));
            }
        }
        else
        {
            _logger.LogInformation(
                "    📅 Weekly Tier: Disabled");
        }

        // Monthly tier
        if (policy.Monthly?.Enabled == true)
        {
            var monthlySnapshots = GetMonthlySnapshotsForLogging(allSnapshots, policy.Monthly);
            _logger.LogInformation(
                "    📅 Monthly Tier:");
            _logger.LogInformation(
                "      Configured Retention: {ConfiguredCount} months on day {DayOfMonth} at hour {Hour}",
                policy.Monthly.RetainCount,
                policy.Monthly.RetainOnDayOfMonth,
                policy.Monthly.RetainAtHour);
            _logger.LogInformation(
                "      Snapshots in This Tier: {ActualCount}",
                monthlySnapshots.Count);
            if (monthlySnapshots.Count > 0)
            {
                var oldest = monthlySnapshots.OrderBy(s => s.CreatedOn).First();
                var newest = monthlySnapshots.OrderByDescending(s => s.CreatedOn).First();
                _logger.LogInformation(
                    "      Age Range: {MinAge} to {MaxAge}",
                    FormatAge(now - newest.CreatedOn),
                    FormatAge(now - oldest.CreatedOn));
            }
        }
        else
        {
            _logger.LogInformation(
                "    📅 Monthly Tier: Disabled");
        }

        _logger.LogInformation(
            "    Total Unique Snapshots Retained: {TotalRetained} (some snapshots may qualify for multiple tiers)",
            totalRetainCount);

        if (totalRetainCount < globalSettings.MinRetainedSnapshots)
        {
            _logger.LogWarning(
                "    ⚠️  System Override: Minimum retention ({MinRetained}) will enforce {Override} snapshots",
                globalSettings.MinRetainedSnapshots,
                globalSettings.MinRetainedSnapshots);
        }
    }

    private List<SnapshotInfo> GetHourlySnapshotsForLogging(
        IReadOnlyList<SnapshotInfo> snapshots,
        int retainCount)
    {
        return snapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(retainCount)
            .ToList();
    }

    private List<SnapshotInfo> GetDailySnapshotsForLogging(
        IReadOnlyList<SnapshotInfo> snapshots,
        GfsDailyRetentionTier daily)
    {
        var now = DateTimeOffset.UtcNow;
        var cutoffDate = now.AddDays(-daily.RetainCount);

        var groupedByDate = snapshots
            .Where(s => s.CreatedOn >= cutoffDate)
            .GroupBy(s => s.CreatedOn.Date);

        var dailySnapshots = new List<SnapshotInfo>();

        foreach (var group in groupedByDate)
        {
            var targetTime = new DateTimeOffset(group.Key.AddHours(daily.RetainAtHour), TimeSpan.Zero);
            var closestSnapshot = group
                .OrderBy(s => Math.Abs((s.CreatedOn - targetTime).TotalMinutes))
                .FirstOrDefault();

            if (closestSnapshot != null)
            {
                dailySnapshots.Add(closestSnapshot);
            }
        }

        return dailySnapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(daily.RetainCount)
            .ToList();
    }

    private List<SnapshotInfo> GetWeeklySnapshotsForLogging(
        IReadOnlyList<SnapshotInfo> snapshots,
        GfsWeeklyRetentionTier weekly)
    {
        var now = DateTimeOffset.UtcNow;
        var cutoffDate = now.AddDays(-weekly.RetainCount * 7);

        var matchingDays = snapshots
            .Where(s => s.CreatedOn >= cutoffDate && s.CreatedOn.DayOfWeek == weekly.RetainOnDayOfWeek)
            .GroupBy(s => GetWeekNumber(s.CreatedOn));

        var weeklySnapshots = new List<SnapshotInfo>();

        foreach (var group in matchingDays)
        {
            var closestSnapshot = group
                .OrderBy(s => Math.Abs(s.CreatedOn.Hour - weekly.RetainAtHour))
                .FirstOrDefault();

            if (closestSnapshot != null)
            {
                weeklySnapshots.Add(closestSnapshot);
            }
        }

        return weeklySnapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(weekly.RetainCount)
            .ToList();
    }

    private List<SnapshotInfo> GetMonthlySnapshotsForLogging(
        IReadOnlyList<SnapshotInfo> snapshots,
        GfsMonthlyRetentionTier monthly)
    {
        var now = DateTimeOffset.UtcNow;
        var cutoffDate = now.AddMonths(-monthly.RetainCount);

        var matchingDays = snapshots
            .Where(s => s.CreatedOn >= cutoffDate && s.CreatedOn.Day == monthly.RetainOnDayOfMonth)
            .GroupBy(s => new { s.CreatedOn.Year, s.CreatedOn.Month });

        var monthlySnapshots = new List<SnapshotInfo>();

        foreach (var group in matchingDays)
        {
            var closestSnapshot = group
                .OrderBy(s => Math.Abs(s.CreatedOn.Hour - monthly.RetainAtHour))
                .FirstOrDefault();

            if (closestSnapshot != null)
            {
                monthlySnapshots.Add(closestSnapshot);
            }
        }

        return monthlySnapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(monthly.RetainCount)
            .ToList();
    }

    private static int GetWeekNumber(DateTimeOffset date)
    {
        var cal = System.Globalization.CultureInfo.InvariantCulture.Calendar;
        return cal.GetWeekOfYear(date.DateTime, System.Globalization.CalendarWeekRule.FirstDay, DayOfWeek.Monday);
    }

    private static string FormatAge(TimeSpan age)
    {
        if (age.TotalDays >= 1)
        {
            return $"{Math.Floor(age.TotalDays)}d {age.Hours}h";
        }
        else if (age.TotalHours >= 1)
        {
            return $"{Math.Floor(age.TotalHours)}h {age.Minutes}m";
        }
        else
        {
            return $"{Math.Floor(age.TotalMinutes)}m";
        }
    }
}
