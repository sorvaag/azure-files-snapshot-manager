using Azure.Demos.StorageManager.Core.Models;
using Azure.Demos.StorageManager.Core.Policies;
using Azure.Demos.StorageManager.Core.Services;
using Azure.Storage.Files.Shares;
using Azure.Storage.Files.Shares.Models;
using Microsoft.Extensions.Logging;

namespace Azure.Demos.StorageManager.Core.Tests.Services;

public class SnapshotManagerTests
{
    private readonly Mock<IFileShareClientFactory> _mockClientFactory;
    private readonly Mock<IRetentionPolicyEvaluator> _mockPolicyEvaluator;
    private readonly Mock<ILogger<SnapshotManager>> _mockLogger;
    private readonly SnapshotManager _snapshotManager;

    public SnapshotManagerTests()
    {
        _mockClientFactory = new Mock<IFileShareClientFactory>();
        _mockPolicyEvaluator = new Mock<IRetentionPolicyEvaluator>();
        _mockLogger = new Mock<ILogger<SnapshotManager>>();

        _snapshotManager = new SnapshotManager(
            _mockClientFactory.Object,
            _mockPolicyEvaluator.Object,
            _mockLogger.Object);
    }

    #region Configuration Tests

    [Fact]
    public void FileShareConfiguration_ShouldGenerateCorrectId()
    {
        // Arrange
        var config = new FileShareConfiguration
        {
            StorageAccountName = "teststorage",
            FileShareName = "testshare"
        };

        // Assert
        config.Id.Should().Be("teststorage/testshare");
    }

    [Fact]
    public void FileShareConfiguration_DefaultValues_ShouldBeCorrect()
    {
        // Arrange
        var config = new FileShareConfiguration
        {
            StorageAccountName = "test",
            FileShareName = "share"
        };

        // Assert
        config.Enabled.Should().BeTrue();
        config.RetentionPolicy.Should().NotBeNull();
        config.SnapshotMetadata.Should().BeEmpty();
    }

    [Fact]
    public void GlobalSettings_DefaultValues_ShouldBeCorrect()
    {
        // Arrange
        var settings = new GlobalSettings();

        // Assert
        settings.MaxSnapshotsThreshold.Should().Be(190);
        settings.MinRetainedSnapshots.Should().Be(24);
        settings.EmergencyCleanupThreshold.Should().Be(195);
        settings.EnableTelemetry.Should().BeTrue();
        settings.RetryPolicy.Should().NotBeNull();
        settings.RetryPolicy.MaxRetries.Should().Be(3);
        settings.RetryPolicy.RetryDelaySeconds.Should().Be(5);
        settings.RetryPolicy.RetryStrategy.Should().Be("exponential");
    }

    #endregion

    #region Retention Policy Model Tests

    [Fact]
    public void RetentionPolicy_DefaultValues_ShouldBeCountBased()
    {
        // Arrange
        var policy = new RetentionPolicy();

        // Assert
        policy.Type.Should().Be("count-based");
        policy.MaxSnapshots.Should().Be(100);
        policy.RetentionHours.Should().Be(168);
    }

    [Fact]
    public void GfsRetentionTier_DefaultValues_ShouldBeEnabled()
    {
        // Arrange
        var tier = new GfsRetentionTier();

        // Assert
        tier.Enabled.Should().BeTrue();
        tier.RetainCount.Should().Be(0);
    }

    [Fact]
    public void GfsDailyRetentionTier_DefaultValues_ShouldRetainAtMidnight()
    {
        // Arrange
        var tier = new GfsDailyRetentionTier();

        // Assert
        tier.RetainAtHour.Should().Be(0);
    }

    [Fact]
    public void GfsWeeklyRetentionTier_DefaultValues_ShouldRetainOnSunday()
    {
        // Arrange
        var tier = new GfsWeeklyRetentionTier();

        // Assert
        tier.RetainOnDayOfWeek.Should().Be(DayOfWeek.Sunday);
        tier.RetainAtHour.Should().Be(0);
    }

    [Fact]
    public void GfsMonthlyRetentionTier_DefaultValues_ShouldRetainOnFirstDay()
    {
        // Arrange
        var tier = new GfsMonthlyRetentionTier();

        // Assert
        tier.RetainOnDayOfMonth.Should().Be(1);
        tier.RetainAtHour.Should().Be(0);
    }

    #endregion

    #region Result Model Tests

    [Fact]
    public void SnapshotResult_Succeeded_ShouldCreateCorrectResult()
    {
        // Act
        var result = SnapshotResult.Succeeded(
            "storage",
            "share",
            "2024-01-01T00:00:00Z",
            DateTimeOffset.UtcNow,
            50,
            100);

        // Assert
        result.Success.Should().BeTrue();
        result.StorageAccountName.Should().Be("storage");
        result.FileShareName.Should().Be("share");
        result.SnapshotId.Should().Be("2024-01-01T00:00:00Z");
        result.CurrentSnapshotCount.Should().Be(50);
        result.DurationMs.Should().Be(100);
        result.ErrorMessage.Should().BeNull();
        result.Exception.Should().BeNull();
        result.ConfigurationId.Should().Be("storage/share");
    }

    [Fact]
    public void SnapshotResult_Failed_ShouldCreateCorrectResult()
    {
        // Arrange
        var exception = new Exception("Test exception");

        // Act
        var result = SnapshotResult.Failed(
            "storage",
            "share",
            "Error message",
            exception,
            150);

        // Assert
        result.Success.Should().BeFalse();
        result.StorageAccountName.Should().Be("storage");
        result.FileShareName.Should().Be("share");
        result.ErrorMessage.Should().Be("Error message");
        result.Exception.Should().Be(exception);
        result.DurationMs.Should().Be(150);
        result.SnapshotId.Should().BeNull();
    }

    [Fact]
    public void CleanupResult_Succeeded_ShouldCreateCorrectResult()
    {
        // Arrange
        var deletedSnapshots = new List<string> { "snap1", "snap2" };

        // Act
        var result = CleanupResult.Succeeded(
            "storage",
            "share",
            2,
            10,
            12,
            10,
            deletedSnapshots,
            200);

        // Assert
        result.Success.Should().BeTrue();
        result.SnapshotsDeleted.Should().Be(2);
        result.SnapshotsRetained.Should().Be(10);
        result.SnapshotCountBefore.Should().Be(12);
        result.SnapshotCountAfter.Should().Be(10);
        result.DeletedSnapshots.Should().HaveCount(2);
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void CleanupResult_PartialSuccess_ShouldIncludeErrors()
    {
        // Arrange
        var deletedSnapshots = new List<string> { "snap1" };
        var errors = new List<string> { "Failed to delete snap2" };

        // Act
        var result = CleanupResult.PartialSuccess(
            "storage",
            "share",
            1,
            11,
            12,
            11,
            deletedSnapshots,
            errors,
            300);

        // Assert
        result.Success.Should().BeFalse();
        result.SnapshotsDeleted.Should().Be(1);
        result.Errors.Should().HaveCount(1);
        result.Errors[0].Should().Contain("snap2");
    }

    #endregion

    #region Snapshot Info Tests

    [Fact]
    public void SnapshotInfo_ShouldStoreMetadataCorrectly()
    {
        // Arrange
        var snapshot = new SnapshotInfo
        {
            SnapshotTime = "2024-01-01T00:00:00Z",
            CreatedOn = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Metadata = new Dictionary<string, string>
            {
                ["key1"] = "value1",
                ["key2"] = "value2"
            },
            ETag = "etag123"
        };

        // Assert
        snapshot.SnapshotTime.Should().Be("2024-01-01T00:00:00Z");
        snapshot.CreatedOn.Year.Should().Be(2024);
        snapshot.Metadata.Should().HaveCount(2);
        snapshot.ETag.Should().Be("etag123");
    }

    #endregion
}
