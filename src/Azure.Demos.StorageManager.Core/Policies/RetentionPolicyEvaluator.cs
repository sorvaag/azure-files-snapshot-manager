using Azure.Demos.StorageManager.Core.Models;

namespace Azure.Demos.StorageManager.Core.Policies;

/// <summary>
/// Evaluates retention policies to determine which snapshots to delete.
/// </summary>
public class RetentionPolicyEvaluator : IRetentionPolicyEvaluator
{
    /// <inheritdoc />
    public IReadOnlyList<SnapshotInfo> EvaluateRetentionPolicy(
        IReadOnlyList<SnapshotInfo> snapshots,
        RetentionPolicy policy,
        int minRetainedSnapshots)
    {
        if (snapshots.Count == 0)
        {
            return [];
        }

        // Get snapshots to retain based on policy type
        var snapshotsToRetain = policy.Type.ToLowerInvariant() switch
        {
            "gfs" => EvaluateGfsPolicy(snapshots, policy),
            "time-based" => EvaluateTimeBasedPolicy(snapshots, policy),
            "count-based" => EvaluateCountBasedPolicy(snapshots, policy),
            _ => EvaluateCountBasedPolicy(snapshots, policy) // Default to count-based
        };

        // Ensure minimum retention is met
        if (snapshotsToRetain.Count < minRetainedSnapshots)
        {
            // Keep the most recent snapshots to meet minimum
            snapshotsToRetain = snapshots
                .OrderByDescending(s => s.CreatedOn)
                .Take(minRetainedSnapshots)
                .ToHashSet();
        }

        // Return snapshots that should be deleted
        return snapshots
            .Where(s => !snapshotsToRetain.Contains(s))
            .ToList();
    }

    private HashSet<SnapshotInfo> EvaluateCountBasedPolicy(
        IReadOnlyList<SnapshotInfo> snapshots,
        RetentionPolicy policy)
    {
        // Keep the most recent N snapshots
        return snapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(policy.MaxSnapshots)
            .ToHashSet();
    }

    private HashSet<SnapshotInfo> EvaluateTimeBasedPolicy(
        IReadOnlyList<SnapshotInfo> snapshots,
        RetentionPolicy policy)
    {
        var cutoffTime = DateTimeOffset.UtcNow.AddHours(-policy.RetentionHours);

        // Keep all snapshots newer than the cutoff
        return snapshots
            .Where(s => s.CreatedOn >= cutoffTime)
            .ToHashSet();
    }

    private HashSet<SnapshotInfo> EvaluateGfsPolicy(
        IReadOnlyList<SnapshotInfo> snapshots,
        RetentionPolicy policy)
    {
        var snapshotsToRetain = new HashSet<SnapshotInfo>();
        var now = DateTimeOffset.UtcNow;

        // Hourly retention (Son)
        if (policy.Hourly?.Enabled == true)
        {
            var hourlySnapshots = GetHourlySnapshots(snapshots, policy.Hourly.RetainCount, now);
            foreach (var snapshot in hourlySnapshots)
            {
                snapshotsToRetain.Add(snapshot);
            }
        }

        // Daily retention (Father)
        if (policy.Daily?.Enabled == true)
        {
            var dailySnapshots = GetDailySnapshots(
                snapshots,
                policy.Daily.RetainCount,
                policy.Daily.RetainAtHour,
                now);
            foreach (var snapshot in dailySnapshots)
            {
                snapshotsToRetain.Add(snapshot);
            }
        }

        // Weekly retention (Grandfather)
        if (policy.Weekly?.Enabled == true)
        {
            var weeklySnapshots = GetWeeklySnapshots(
                snapshots,
                policy.Weekly.RetainCount,
                policy.Weekly.RetainOnDayOfWeek,
                policy.Weekly.RetainAtHour,
                now);
            foreach (var snapshot in weeklySnapshots)
            {
                snapshotsToRetain.Add(snapshot);
            }
        }

        // Monthly retention (Grandfather)
        if (policy.Monthly?.Enabled == true)
        {
            var monthlySnapshots = GetMonthlySnapshots(
                snapshots,
                policy.Monthly.RetainCount,
                policy.Monthly.RetainOnDayOfMonth,
                policy.Monthly.RetainAtHour,
                now);
            foreach (var snapshot in monthlySnapshots)
            {
                snapshotsToRetain.Add(snapshot);
            }
        }

        return snapshotsToRetain;
    }

    private IEnumerable<SnapshotInfo> GetHourlySnapshots(
        IReadOnlyList<SnapshotInfo> snapshots,
        int retainCount,
        DateTimeOffset now)
    {
        // Keep the most recent N hourly snapshots
        return snapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(retainCount);
    }

    private IEnumerable<SnapshotInfo> GetDailySnapshots(
        IReadOnlyList<SnapshotInfo> snapshots,
        int retainCount,
        int retainAtHour,
        DateTimeOffset now)
    {
        var dailySnapshots = new List<SnapshotInfo>();
        var cutoffDate = now.AddDays(-retainCount);

        // Group by date and find the closest snapshot to the target hour
        var groupedByDate = snapshots
            .Where(s => s.CreatedOn >= cutoffDate)
            .GroupBy(s => s.CreatedOn.Date);

        foreach (var group in groupedByDate)
        {
            // Find the snapshot closest to the target hour
            var targetTime = new DateTimeOffset(group.Key.AddHours(retainAtHour), TimeSpan.Zero);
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
            .Take(retainCount);
    }

    private IEnumerable<SnapshotInfo> GetWeeklySnapshots(
        IReadOnlyList<SnapshotInfo> snapshots,
        int retainCount,
        DayOfWeek retainOnDayOfWeek,
        int retainAtHour,
        DateTimeOffset now)
    {
        var weeklySnapshots = new List<SnapshotInfo>();
        var cutoffDate = now.AddDays(-retainCount * 7);

        // Group by week and find the closest snapshot to the target day and hour
        var matchingDays = snapshots
            .Where(s => s.CreatedOn >= cutoffDate && s.CreatedOn.DayOfWeek == retainOnDayOfWeek)
            .GroupBy(s => GetWeekNumber(s.CreatedOn));

        foreach (var group in matchingDays)
        {
            // Find the snapshot closest to the target hour
            var closestSnapshot = group
                .OrderBy(s => Math.Abs(s.CreatedOn.Hour - retainAtHour))
                .FirstOrDefault();

            if (closestSnapshot != null)
            {
                weeklySnapshots.Add(closestSnapshot);
            }
        }

        return weeklySnapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(retainCount);
    }

    private IEnumerable<SnapshotInfo> GetMonthlySnapshots(
        IReadOnlyList<SnapshotInfo> snapshots,
        int retainCount,
        int retainOnDayOfMonth,
        int retainAtHour,
        DateTimeOffset now)
    {
        var monthlySnapshots = new List<SnapshotInfo>();
        var cutoffDate = now.AddMonths(-retainCount);

        // Group by month and find the closest snapshot to the target day
        var groupedByMonth = snapshots
            .Where(s => s.CreatedOn >= cutoffDate)
            .GroupBy(s => new { s.CreatedOn.Year, s.CreatedOn.Month });

        foreach (var group in groupedByMonth)
        {
            // Find snapshots on or close to the target day of month
            var targetDay = Math.Min(retainOnDayOfMonth, DateTime.DaysInMonth(group.Key.Year, group.Key.Month));
            var targetDate = new DateTime(group.Key.Year, group.Key.Month, targetDay);

            var closestSnapshot = group
                .OrderBy(s => Math.Abs((s.CreatedOn.Date - targetDate).TotalDays))
                .ThenBy(s => Math.Abs(s.CreatedOn.Hour - retainAtHour))
                .FirstOrDefault();

            if (closestSnapshot != null)
            {
                monthlySnapshots.Add(closestSnapshot);
            }
        }

        return monthlySnapshots
            .OrderByDescending(s => s.CreatedOn)
            .Take(retainCount);
    }

    private static int GetWeekNumber(DateTimeOffset date)
    {
        var jan1 = new DateTimeOffset(date.Year, 1, 1, 0, 0, 0, date.Offset);
        return (date.DayOfYear - 1) / 7 + 1;
    }
}
