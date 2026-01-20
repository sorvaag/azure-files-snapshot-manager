using Azure.Demos.StorageManager.Core.Models;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Azure.Demos.StorageManager.Core.Tests.Models;

public class ConfigurationSerializationTests
{
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    [Fact]
    public void SnapshotConfiguration_ShouldSerializeAndDeserializeCorrectly()
    {
        // Arrange
        var config = new SnapshotConfiguration
        {
            Version = "1.0",
            GlobalSettings = new GlobalSettings
            {
                MaxSnapshotsThreshold = 185,
                MinRetainedSnapshots = 30,
                EmergencyCleanupThreshold = 192
            },
            FileShares =
            [
                new FileShareConfiguration
                {
                    StorageAccountName = "teststorage",
                    FileShareName = "testshare",
                    Enabled = true,
                    RetentionPolicy = new RetentionPolicy
                    {
                        Type = "gfs",
                        Hourly = new GfsRetentionTier
                        {
                            Enabled = true,
                            RetainCount = 48
                        }
                    }
                }
            ]
        };

        // Act
        var json = JsonSerializer.Serialize(config, _jsonOptions);
        var deserialized = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

        // Assert
        _ = deserialized.Should().NotBeNull();
        _ = deserialized!.Version.Should().Be("1.0");
        _ = deserialized.GlobalSettings.MaxSnapshotsThreshold.Should().Be(185);
        _ = deserialized.GlobalSettings.MinRetainedSnapshots.Should().Be(30);
        _ = deserialized.FileShares.Should().HaveCount(1);
        _ = deserialized.FileShares[0].StorageAccountName.Should().Be("teststorage");
        _ = deserialized.FileShares[0].RetentionPolicy.Type.Should().Be("gfs");
        _ = deserialized.FileShares[0].RetentionPolicy.Hourly!.RetainCount.Should().Be(48);
    }

    [Fact]
    public void Configuration_ShouldDeserializeFromSampleJson()
    {
        // Arrange
        var json = """
        {
          "version": "1.0",
          "globalSettings": {
            "maxSnapshotsThreshold": 190,
            "minRetainedSnapshots": 24,
            "emergencyCleanupThreshold": 195,
            "enableTelemetry": true,
            "retryPolicy": {
              "maxRetries": 3,
              "retryDelaySeconds": 5,
              "retryStrategy": "exponential"
            }
          },
          "fileShares": [
            {
              "storageAccountName": "mystorageaccount",
              "fileShareName": "myfileshare",
              "enabled": true,
              "retentionPolicy": {
                "type": "gfs",
                "hourly": {
                  "enabled": true,
                  "retainCount": 48
                },
                "daily": {
                  "enabled": true,
                  "retainCount": 30,
                  "retainAtHour": 0
                },
                "weekly": {
                  "enabled": true,
                  "retainCount": 12,
                  "retainOnDayOfWeek": "Sunday",
                  "retainAtHour": 0
                },
                "monthly": {
                  "enabled": true,
                  "retainCount": 12,
                  "retainOnDayOfMonth": 1,
                  "retainAtHour": 0
                }
              },
              "snapshotMetadata": {
                "department": "IT",
                "environment": "production"
              }
            }
          ]
        }
        """;

        // Act
        var config = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

        // Assert
        _ = config.Should().NotBeNull();
        _ = config!.Version.Should().Be("1.0");
        _ = config.GlobalSettings.MaxSnapshotsThreshold.Should().Be(190);
        _ = config.GlobalSettings.RetryPolicy.MaxRetries.Should().Be(3);

        _ = config.FileShares.Should().HaveCount(1);
        var fileShare = config.FileShares[0];
        _ = fileShare.StorageAccountName.Should().Be("mystorageaccount");
        _ = fileShare.FileShareName.Should().Be("myfileshare");
        _ = fileShare.Enabled.Should().BeTrue();

        _ = fileShare.RetentionPolicy.Type.Should().Be("gfs");
        _ = fileShare.RetentionPolicy.Hourly!.Enabled.Should().BeTrue();
        _ = fileShare.RetentionPolicy.Hourly.RetainCount.Should().Be(48);
        _ = fileShare.RetentionPolicy.Daily!.RetainCount.Should().Be(30);
        _ = fileShare.RetentionPolicy.Daily.RetainAtHour.Should().Be(0);
        _ = fileShare.RetentionPolicy.Weekly!.RetainOnDayOfWeek.Should().Be(DayOfWeek.Sunday);
        _ = fileShare.RetentionPolicy.Monthly!.RetainOnDayOfMonth.Should().Be(1);

        _ = fileShare.SnapshotMetadata.Should().ContainKey("department");
        _ = fileShare.SnapshotMetadata["department"].Should().Be("IT");
    }

    [Fact]
    public void Configuration_ShouldHandleCountBasedPolicy()
    {
        // Arrange
        var json = """
        {
          "version": "1.0",
          "globalSettings": {},
          "fileShares": [
            {
              "storageAccountName": "storage",
              "fileShareName": "share",
              "retentionPolicy": {
                "type": "count-based",
                "maxSnapshots": 150
              }
            }
          ]
        }
        """;

        // Act
        var config = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

        // Assert
        _ = config.Should().NotBeNull();
        _ = config!.FileShares[0].RetentionPolicy.Type.Should().Be("count-based");
        _ = config.FileShares[0].RetentionPolicy.MaxSnapshots.Should().Be(150);
    }

    [Fact]
    public void Configuration_ShouldHandleTimeBasedPolicy()
    {
        // Arrange
        var json = """
        {
          "version": "1.0",
          "globalSettings": {},
          "fileShares": [
            {
              "storageAccountName": "storage",
              "fileShareName": "share",
              "retentionPolicy": {
                "type": "time-based",
                "retentionHours": 336
              }
            }
          ]
        }
        """;

        // Act
        var config = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

        // Assert
        _ = config.Should().NotBeNull();
        _ = config!.FileShares[0].RetentionPolicy.Type.Should().Be("time-based");
        _ = config.FileShares[0].RetentionPolicy.RetentionHours.Should().Be(336);
    }

    [Fact]
    public void Configuration_ShouldHandleMultipleFileShares()
    {
        // Arrange
        var json = """
        {
          "version": "1.0",
          "globalSettings": {},
          "fileShares": [
            {
              "storageAccountName": "storage1",
              "fileShareName": "share1",
              "enabled": true
            },
            {
              "storageAccountName": "storage2",
              "fileShareName": "share2",
              "enabled": false
            },
            {
              "storageAccountName": "storage1",
              "fileShareName": "share3",
              "enabled": true
            }
          ]
        }
        """;

        // Act
        var config = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

        // Assert
        _ = config.Should().NotBeNull();
        _ = config!.FileShares.Should().HaveCount(3);
        _ = config.FileShares.Count(fs => fs.Enabled).Should().Be(2);
        _ = config.FileShares.Count(fs => !fs.Enabled).Should().Be(1);
    }

    [Fact]
    public void Configuration_ShouldPreserveSnapshotMetadata()
    {
        // Arrange
        var config = new SnapshotConfiguration
        {
            FileShares =
            [
                new FileShareConfiguration
                {
                    StorageAccountName = "storage",
                    FileShareName = "share",
                    SnapshotMetadata = new Dictionary<string, string>
                    {
                        ["app"] = "myapp",
                        ["tier"] = "premium",
                        ["owner"] = "team@example.com"
                    }
                }
            ]
        };

        // Act
        var json = JsonSerializer.Serialize(config, _jsonOptions);
        var deserialized = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

        // Assert
        _ = deserialized!.FileShares[0].SnapshotMetadata.Should().HaveCount(3);
        _ = deserialized.FileShares[0].SnapshotMetadata["app"].Should().Be("myapp");
        _ = deserialized.FileShares[0].SnapshotMetadata["tier"].Should().Be("premium");
        _ = deserialized.FileShares[0].SnapshotMetadata["owner"].Should().Be("team@example.com");
    }
}
