# Azure File Share Snapshot Manager

A robust, production-ready Azure Functions application that automates the creation and cleanup of Azure File Share snapshots with sophisticated retention policies. This solution addresses the limitation of Azure Files Backup, which only supports snapshot intervals of 4 hours or more, by implementing custom hourly snapshot management using the Azure SDK.

## Features

- **Automated Snapshot Creation**: Create snapshots on a configurable schedule (default: hourly)
- **Intelligent Retention Policies**: Support for GFS (Grandfather-Father-Son), time-based, and count-based retention strategies
- **Emergency Cleanup**: Automatic prevention of exceeding Azure's 200 snapshot limit per file share
- **Multi-Share Management**: Manage snapshots across multiple storage accounts and file shares from a single configuration
- **Managed Identity Authentication**: Secure, keyless authentication using Azure Managed Identity
- **Comprehensive Logging**: Detailed logging with Application Insights integration
- **Configurable Retention**: Per-share retention policies with global safety thresholds

## Architecture

The application consists of two timer-triggered Azure Functions:

### CreateSnapshotFunction
- **Schedule**: Configurable via `SnapshotCreationSchedule` (default: hourly)
- **Purpose**: Creates snapshots for all enabled file shares
- **Features**:
  - Pre-creation validation to prevent exceeding snapshot limits
  - Emergency cleanup if approaching the 200 snapshot limit
  - Metadata tagging for retention tracking
  - Per-share success/failure logging

### CleanupSnapshotFunction
- **Schedule**: Configurable via `SnapshotCleanupSchedule` (default: daily at 2:00 AM UTC)
- **Purpose**: Removes snapshots based on configured retention policies
- **Features**:
  - Supports multiple retention strategies (GFS, time-based, count-based)
  - Safety mechanism to ensure minimum retention count is always maintained
  - Detailed cleanup reporting with before/after snapshot counts

## How it works

### Timer Triggers

Both functions use Azure Functions [Timer Triggers](https://learn.microsoft.com/azure/azure-functions/functions-bindings-timer) with [CRON expressions](https://en.wikipedia.org/wiki/Cron#CRON_expression) to define their execution schedules.

**CRON Expression Format**: `{second} {minute} {hour} {day} {month} {day-of-week}`

**Examples**:
- `0 0 * * * *` - Every hour at minute 0
- `0 */30 * * * *` - Every 30 minutes
- `0 0 2 * * *` - Daily at 2:00 AM UTC
- `0 0 0 * * 0` - Weekly on Sunday at midnight

### Configuration Management

The application loads its configuration from a JSON file that can be stored either:
- **Locally** (for development): `config/fileshare-config.json`
- **Azure Blob Storage** (for production): Configured via `CONFIG_STORAGE_ACCOUNT`, `CONFIG_CONTAINER_NAME`, and `CONFIG_BLOB_NAME`

Configuration is loaded at the start of each function execution, allowing dynamic updates without redeployment.

### Retention Policies

The application supports three types of retention policies:

#### 1. GFS (Grandfather-Father-Son) Retention
Best for production workloads requiring comprehensive backup coverage:
```json
{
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
}
```

#### 2. Count-Based Retention
Simplest option - keeps the N most recent snapshots:
```json
{
  "type": "count-based",
  "maxSnapshots": 100
}
```

#### 3. Time-Based Retention
Keeps all snapshots within a specified time window:
```json
{
  "type": "time-based",
  "retentionHours": 168
}
```

## Configuration File Format

### Complete Configuration Example

```json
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
    },
    {
      "storageAccountName": "mystorageaccount2",
      "fileShareName": "datafileshare",
      "enabled": true,
      "retentionPolicy": {
        "type": "count-based",
        "maxSnapshots": 100
      },
      "snapshotMetadata": {
        "department": "Engineering",
        "environment": "staging"
      }
    }
  ]
}
```

### Configuration Properties

#### Global Settings

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `maxSnapshotsThreshold` | int | 190 | Maximum snapshots before blocking new snapshot creation |
| `minRetainedSnapshots` | int | 24 | Minimum snapshots to always keep during cleanup |
| `emergencyCleanupThreshold` | int | 195 | Trigger emergency cleanup when count exceeds this |
| `enableTelemetry` | bool | true | Enable Application Insights telemetry |

#### File Share Configuration

| Property | Type | Required | Description |
|----------|------|----------|-------------|
| `storageAccountName` | string | Yes | Name of the Azure Storage Account |
| `fileShareName` | string | Yes | Name of the file share within the storage account |
| `enabled` | bool | Yes | Enable/disable snapshot management for this share |
| `retentionPolicy` | object | Yes | Retention policy configuration (see below) |
| `snapshotMetadata` | object | No | Custom metadata to attach to each snapshot |

#### Retention Policy Configuration

**Type: gfs**

| Property | Type | Description |
|----------|------|-------------|
| `hourly.enabled` | bool | Enable hourly retention tier |
| `hourly.retainCount` | int | Number of hourly snapshots to keep |
| `daily.enabled` | bool | Enable daily retention tier |
| `daily.retainCount` | int | Number of daily snapshots to keep |
| `daily.retainAtHour` | int | Hour of day (0-23) to designate as daily snapshot |
| `weekly.enabled` | bool | Enable weekly retention tier |
| `weekly.retainCount` | int | Number of weekly snapshots to keep |
| `weekly.retainOnDayOfWeek` | string | Day of week (Sunday-Saturday) for weekly snapshots |
| `weekly.retainAtHour` | int | Hour of day for weekly snapshots |
| `monthly.enabled` | bool | Enable monthly retention tier |
| `monthly.retainCount` | int | Number of monthly snapshots to keep |
| `monthly.retainOnDayOfMonth` | int | Day of month (1-31) for monthly snapshots |
| `monthly.retainAtHour` | int | Hour of day for monthly snapshots |

**Type: count-based**

| Property | Type | Description |
|----------|------|-------------|
| `maxSnapshots` | int | Maximum number of snapshots to retain |

**Type: time-based**

| Property | Type | Description |
|----------|------|-------------|
| `retentionHours` | int | Number of hours to retain snapshots |

## Local Development Setup

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local)
- Azure Storage Account with File Share(s)
- Azure CLI (for authentication)

### Configuration

1. Copy the sample configuration file to the `config` directory:
   ```bash
   mkdir -p config
   cp config/fileshare-config.sample.json config/fileshare-config.json
   ```

2. Update `local.settings.json` with your settings:
   ```json
   {
     "Values": {
       "CONFIG_LOCAL_PATH": "config/fileshare-config.json",
       "MANAGED_IDENTITY_CLIENT_ID": "",
       "SnapshotCreationSchedule": "0 0 * * * *",
       "SnapshotCleanupSchedule": "0 0 2 * * *"
     }
   }
   ```

3. Update `config/fileshare-config.json` with your storage account and file share details

4. Authenticate with Azure CLI:
   ```bash
   az login
   ```

5. Run the function locally:
   ```bash
   func start
   ```

## Deployment

### Azure Resources Required

- **Azure Function App** (Flex Consumption plan recommended)
- **Azure Storage Account(s)** with File Share(s)
- **Managed Identity** with the following RBAC roles:
  - `Storage File Data Privileged Contributor` on each storage account
  - `Storage Blob Data Reader` on configuration storage account (if using blob configuration)

### Application Settings

Configure the following application settings in your Azure Function App:

```
FUNCTIONS_WORKER_RUNTIME=dotnet-isolated
FUNCTIONS_EXTENSION_VERSION=~4
SnapshotCreationSchedule=0 0 * * * *
SnapshotCleanupSchedule=0 0 2 * * *
CONFIG_STORAGE_ACCOUNT=<your-config-storage-account>
CONFIG_CONTAINER_NAME=snapshot-config
CONFIG_BLOB_NAME=fileshare-config.json
MANAGED_IDENTITY_CLIENT_ID=<your-managed-identity-client-id>
MAX_SNAPSHOTS_THRESHOLD=190
MIN_RETAINED_SNAPSHOTS=24
```

## Monitoring and Logging

The application integrates with Application Insights for comprehensive monitoring:

- **Snapshot Creation Events**: Success/failure per file share with snapshot count
- **Cleanup Events**: Deleted/retained counts with retention policy details
- **Emergency Cleanup Alerts**: Triggered when approaching snapshot limits
- **Performance Metrics**: Function execution duration and snapshot operation times
- **Error Tracking**: Detailed error logs with context for troubleshooting

### Sample Log Queries

**View snapshot creation activity:**
```kusto
traces
| where message contains "Snapshot created successfully"
| project timestamp, message, customDimensions
| order by timestamp desc
```

**Monitor snapshot counts:**
```kusto
traces
| where message contains "TotalCount"
| extend snapshotCount = extract("TotalCount: ([0-9]+)", 1, message)
| project timestamp, snapshotCount
| order by timestamp desc
```

## Safety Features

1. **Pre-Creation Validation**: Checks current snapshot count before creating new snapshots
2. **Emergency Cleanup**: Automatically triggered when approaching the 200 snapshot limit
3. **Minimum Retention**: Ensures a minimum number of snapshots are always retained
4. **Per-Share Enable/Disable**: Individual file shares can be disabled without removing configuration
5. **Retry Logic**: Configurable retry policy for transient failures
6. **Dry-Run Support**: Test retention policies without actually deleting snapshots (can be enabled in code)

## Learn More

- [Azure Files Snapshots Overview](https://learn.microsoft.com/azure/storage/files/storage-snapshots-files)
- [Azure Functions Timer Trigger](https://learn.microsoft.com/azure/azure-functions/functions-bindings-timer)
- [Azure Storage Files SDK for .NET](https://learn.microsoft.com/dotnet/api/overview/azure/storage.files.shares-readme)
- [Managed Identity Overview](https://learn.microsoft.com/azure/active-directory/managed-identities-azure-resources/overview)
- [CRON Expressions](https://en.wikipedia.org/wiki/Cron#CRON_expression)