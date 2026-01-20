using Azure.Demos.StorageManager.Core.Models;
using Azure.Demos.StorageManager.Core.Policies;

namespace Azure.Demos.StorageManager.Core.Tests.Policies;

public class RetentionPolicyEvaluatorTests
{
    private readonly RetentionPolicyEvaluator _evaluator;

    public RetentionPolicyEvaluatorTests()
    {
        _evaluator = new RetentionPolicyEvaluator();
    }

    #region Count-Based Policy Tests

    [Fact]
    public void CountBasedPolicy_WhenSnapshotsWithinLimit_ShouldReturnNoSnapshotsToDelete()
    {
        // Arrange
        var snapshots = CreateSnapshots(10);
        var policy = new RetentionPolicy
        {
            Type = "count-based",
            MaxSnapshots = 20
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 5);

        // Assert
        _ = result.Should().BeEmpty();
    }

    [Fact]
    public void CountBasedPolicy_WhenSnapshotsExceedLimit_ShouldReturnOldestToDelete()
    {
        // Arrange
        var snapshots = CreateSnapshots(30);
        var policy = new RetentionPolicy
        {
            Type = "count-based",
            MaxSnapshots = 20
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 5);

        // Assert
        _ = result.Should().HaveCount(10);
        _ = result.Should().AllSatisfy(s =>
        {
            // Should be the oldest 10 snapshots
            var retainedSnapshots = snapshots.Except(result);
            _ = retainedSnapshots.All(r => r.CreatedOn >= s.CreatedOn).Should().BeTrue();
        });
    }

    [Fact]
    public void CountBasedPolicy_WhenResultBelowMinimum_ShouldRetainMinimumSnapshots()
    {
        // Arrange
        var snapshots = CreateSnapshots(10);
        var policy = new RetentionPolicy
        {
            Type = "count-based",
            MaxSnapshots = 5
        };

        // Act - with minimum retained of 8
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 8);

        // Assert - should only delete 2, keeping 8
        _ = result.Should().HaveCount(2);
    }

    #endregion

    #region Time-Based Policy Tests

    [Fact]
    public void TimeBasedPolicy_WhenAllSnapshotsWithinRetention_ShouldReturnNoSnapshotsToDelete()
    {
        // Arrange
        var now = DateTimeOffset.UtcNow;
        var snapshots = new List<SnapshotInfo>
        {
            CreateSnapshot(now.AddHours(-1)),
            CreateSnapshot(now.AddHours(-2)),
            CreateSnapshot(now.AddHours(-3))
        };

        var policy = new RetentionPolicy
        {
            Type = "time-based",
            RetentionHours = 24
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 1);

        // Assert
        _ = result.Should().BeEmpty();
    }

    [Fact]
    public void TimeBasedPolicy_WhenSomeSnapshotsExpired_ShouldReturnExpiredSnapshots()
    {
        // Arrange
        var now = DateTimeOffset.UtcNow;
        var snapshots = new List<SnapshotInfo>
        {
            CreateSnapshot(now.AddHours(-1)),
            CreateSnapshot(now.AddHours(-12)),
            CreateSnapshot(now.AddHours(-48)),  // Expired
            CreateSnapshot(now.AddHours(-72))   // Expired
        };

        var policy = new RetentionPolicy
        {
            Type = "time-based",
            RetentionHours = 24
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 1);

        // Assert
        _ = result.Should().HaveCount(2);
        _ = result.All(s => s.CreatedOn < now.AddHours(-24)).Should().BeTrue();
    }

    [Fact]
    public void TimeBasedPolicy_WhenAllExpiredButMinimumRequired_ShouldRetainMinimum()
    {
        // Arrange
        var now = DateTimeOffset.UtcNow;
        var snapshots = new List<SnapshotInfo>
        {
            CreateSnapshot(now.AddDays(-10)),
            CreateSnapshot(now.AddDays(-11)),
            CreateSnapshot(now.AddDays(-12)),
            CreateSnapshot(now.AddDays(-13))
        };

        var policy = new RetentionPolicy
        {
            Type = "time-based",
            RetentionHours = 24 // All snapshots are older than 24 hours
        };

        // Act - with minimum retained of 3
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 3);

        // Assert - should only delete 1, keeping 3
        _ = result.Should().HaveCount(1);
    }

    #endregion

    #region GFS Policy Tests

    [Fact]
    public void GfsPolicy_WhenHourlyEnabled_ShouldRetainRecentHourlySnapshots()
    {
        // Arrange
        _ = DateTimeOffset.UtcNow;
        var snapshots = CreateHourlySnapshotsFromNow(100); // 100 hourly snapshots

        var policy = new RetentionPolicy
        {
            Type = "gfs",
            Hourly = new GfsRetentionTier
            {
                Enabled = true,
                RetainCount = 48
            }
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 10);

        // Assert - should retain 48 most recent
        _ = result.Should().HaveCount(52); // 100 - 48 = 52 to delete
    }

    [Fact]
    public void GfsPolicy_WithAllTiersEnabled_ShouldRetainCorrectSnapshots()
    {
        // Arrange
        _ = DateTimeOffset.UtcNow;
        // Create 3 months of hourly snapshots (approx 2160 snapshots, but we'll use less for test)
        var snapshots = CreateHourlySnapshotsFromNow(200);

        var policy = new RetentionPolicy
        {
            Type = "gfs",
            Hourly = new GfsRetentionTier
            {
                Enabled = true,
                RetainCount = 24
            },
            Daily = new GfsDailyRetentionTier
            {
                Enabled = true,
                RetainCount = 7,
                RetainAtHour = 0
            },
            Weekly = new GfsWeeklyRetentionTier
            {
                Enabled = true,
                RetainCount = 4,
                RetainOnDayOfWeek = DayOfWeek.Sunday,
                RetainAtHour = 0
            },
            Monthly = new GfsMonthlyRetentionTier
            {
                Enabled = true,
                RetainCount = 3,
                RetainOnDayOfMonth = 1,
                RetainAtHour = 0
            }
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 10);

        // Assert - result should be less than total minus retained count
        // The exact number depends on snapshot timing, but should be reasonable
        var retained = snapshots.Except(result).ToList();
        _ = retained.Count.Should().BeGreaterThanOrEqualTo(10); // At least minimum
        _ = retained.Count.Should().BeLessThanOrEqualTo(38); // Max: 24 + 7 + 4 + 3 = 38
    }

    [Fact]
    public void GfsPolicy_WithNoTiersEnabled_ShouldRetainMinimum()
    {
        // Arrange
        var snapshots = CreateSnapshots(50);
        var policy = new RetentionPolicy
        {
            Type = "gfs"
            // No tiers configured
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 10);

        // Assert - should retain at least minimum
        var retained = snapshots.Except(result).ToList();
        _ = retained.Count.Should().BeGreaterThanOrEqualTo(10);
    }

    #endregion

    #region Edge Cases

    [Fact]
    public void EvaluateRetentionPolicy_WithEmptySnapshots_ShouldReturnEmptyList()
    {
        // Arrange
        var snapshots = new List<SnapshotInfo>();
        var policy = new RetentionPolicy { Type = "count-based", MaxSnapshots = 10 };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 5);

        // Assert
        _ = result.Should().BeEmpty();
    }

    [Fact]
    public void EvaluateRetentionPolicy_WithUnknownPolicyType_ShouldDefaultToCountBased()
    {
        // Arrange
        var snapshots = CreateSnapshots(30);
        var policy = new RetentionPolicy
        {
            Type = "unknown-policy-type",
            MaxSnapshots = 20
        };

        // Act
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 5);

        // Assert - should behave like count-based
        _ = result.Should().HaveCount(10);
    }

    [Fact]
    public void EvaluateRetentionPolicy_WhenFewerThanMinimum_ShouldNotDelete()
    {
        // Arrange
        var snapshots = CreateSnapshots(5);
        var policy = new RetentionPolicy
        {
            Type = "count-based",
            MaxSnapshots = 2
        };

        // Act - minimum is higher than max, so should retain minimum
        var result = _evaluator.EvaluateRetentionPolicy(snapshots, policy, minRetainedSnapshots: 10);

        // Assert - should not delete any since we have fewer than minimum
        _ = result.Should().BeEmpty();
    }

    #endregion

    #region Helper Methods

    private static List<SnapshotInfo> CreateSnapshots(int count)
    {
        var now = DateTimeOffset.UtcNow;
        return [.. Enumerable.Range(0, count).Select(i => CreateSnapshot(now.AddHours(-i)))];
    }

    private static List<SnapshotInfo> CreateHourlySnapshotsFromNow(int hours)
    {
        var now = DateTimeOffset.UtcNow;
        // Round to the start of the current hour for consistency
        var startTime = new DateTimeOffset(
            now.Year, now.Month, now.Day, now.Hour, 0, 0, now.Offset);

        return [.. Enumerable.Range(0, hours)
            .Select(i =>
            {
                var time = startTime.AddHours(-i);
                return CreateSnapshot(time);
            })];
    }

    private static SnapshotInfo CreateSnapshot(DateTimeOffset createdOn)
    {
        return new SnapshotInfo
        {
            SnapshotTime = createdOn.ToString("O"),
            CreatedOn = createdOn,
            Metadata = new Dictionary<string, string>
            {
                ["CreatedBy"] = "Test"
            }
        };
    }

    #endregion
}
