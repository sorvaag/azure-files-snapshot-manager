# Azure File Share Snapshot Management Solution - Requirements Document

## Executive Summary

This document outlines the comprehensive requirements for an Azure Function-based solution to manage hourly snapshots of Azure Storage Account SMB File Shares. The solution addresses the limitation of Azure Files Backup, which only supports snapshot intervals of 4 hours or more, by implementing custom snapshot management using the Azure SDK.

## 1. Business Requirements

### 1.1 Primary Objectives

- **Hourly Snapshot Creation**: Create snapshots of Azure File Shares on an hourly schedule (or other configurable intervals)
- **Automated Cleanup**: Prevent exceeding the 200 snapshot limit per file share through intelligent retention policies
- **Reliable Operation**: Ensure consistent snapshot creation and cleanup with proper error handling and monitoring
- **Cost Optimization**: Minimize costs through efficient execution and appropriate retention policies

### 1.2 Key Constraints

- **Maximum Snapshot Limit**: Azure File Shares support a maximum of 200 total recovery points (snapshots) per file share at any point in time
- **Retention Warning**: Approaching the 200 limit requires immediate cleanup to prevent snapshot creation failures
- **Platform**: Must run on Azure Function Flex Consumption plan on Linux
- **Authentication**: Must use Managed Identity for secure, keyless authentication

## 2. Technical Requirements

### 2.1 Platform & Hosting

| Component | Requirement |
|-----------|-------------|
| **Hosting Plan** | Azure Functions Flex Consumption |
| **Operating System** | Linux |
| **Runtime** | .NET 8 (Isolated Worker Model) |
| **Language** | C# |

#### 2.1.1 Azure Functions Flex Consumption Benefits

The solution leverages Flex Consumption for:
- Event-driven scaling (up to 1000 instances)
- Scale to zero for cost optimization
- Virtual network support for secure connectivity
- Fast scale-out capabilities
- Execution-based billing model

### 2.2 Azure SDK Dependencies

| Package | Purpose | Version |
|---------|---------|---------|
| `Azure.Storage.Files.Shares` | File share snapshot operations | Latest stable (v12.24.0+) |
| `Azure.Identity` | Managed Identity authentication | Latest stable |
| `Microsoft.Azure.Functions.Worker` | Azure Functions isolated worker model | Latest stable |
| `Microsoft.Azure.Functions.Worker.Sdk` | Azure Functions SDK | Latest stable |

### 2.3 Architecture Components

```
┌─────────────────────────────────────────────────────────────┐
│                    Azure Function App                        │
│                 (Flex Consumption - Linux)                   │
├─────────────────────────────────────────────────────────────┤
│                                                               │
│  ┌────────────────────────────────────────────────────┐     │
│  │  Timer-Triggered Function                          │     │
│  │  - CreateSnapshotFunction                          │     │
│  │  - Hourly execution (configurable)                 │     │
│  └────────────────────────────────────────────────────┘     │
│                                                               │
│  ┌────────────────────────────────────────────────────┐     │
│  │  Timer-Triggered Function                          │     │
│  │  - CleanupSnapshotFunction                         │     │
│  │  - Configurable retention execution                │     │
│  └────────────────────────────────────────────────────┘     │
│                                                               │
│  ┌────────────────────────────────────────────────────┐     │
│  │  Core Library (Separate Project)                   │     │
│  │  - SnapshotManager                                 │     │
│  │  - FileShareClientFactory                          │     │
│  │  - RetentionPolicy                                 │     │
│  │  - Configuration Models                            │     │
│  └────────────────────────────────────────────────────┘     │
│                                                               │
└─────────────────────────────────────────────────────────────┘
                            │
                            │ Managed Identity
                            │ Authentication
                            ▼
┌─────────────────────────────────────────────────────────────┐
│              Azure Storage Account(s)                        │
│  ┌─────────────────┐  ┌─────────────────┐                  │
│  │  File Share 1   │  │  File Share 2   │  ...             │
│  │  - Snapshots    │  │  - Snapshots    │                  │
│  └─────────────────┘  └─────────────────┘                  │
└─────────────────────────────────────────────────────────────┘
```

## 3. Functional Requirements

### 3.1 Snapshot Creation Function

#### 3.1.1 Core Functionality

- **Function Type**: Timer-triggered Azure Function
- **Default Schedule**: Hourly execution (configurable via CRON expression)
- **Operation**: Create snapshots for all configured file shares
- **Metadata**: Tag snapshots with creation timestamp and metadata for retention tracking

#### 3.1.2 Snapshot Creation Process

1. Load configuration from JSON document (Blob Storage or App Configuration)
2. Authenticate to Azure Storage using Managed Identity
3. For each configured file share:
   - Verify current snapshot count is below threshold (configurable, default: 190)
   - Create snapshot using `ShareClient.CreateSnapshotAsync()`
   - Add metadata with creation time, retention policy, and custom tags
   - Log success/failure with appropriate telemetry
4. Handle errors and retry transient failures
5. Report metrics (snapshots created, failures, execution time)

#### 3.1.3 Pre-Creation Validation

```csharp
// Pseudocode
if (currentSnapshotCount >= MaxSnapshotsThreshold) // default: 190
{
    // Log warning
    // Skip snapshot creation
    // Trigger alert
    // Attempt emergency cleanup
}
```

### 3.2 Snapshot Cleanup Function

#### 3.2.1 Core Functionality

- **Function Type**: Timer-triggered Azure Function
- **Default Schedule**: Daily execution (configurable via CRON expression)
- **Operation**: Remove snapshots based on retention policies
- **Safety Mechanism**: Ensure minimum retention count is always maintained

#### 3.2.2 Cleanup Strategy

Support multiple retention strategies:

1. **Time-Based Retention**
   - Hourly snapshots: Keep last N hours (default: 48 hours = 48 snapshots)
   - Daily snapshots: Keep last N days (default: 30 days = 30 snapshots)
   - Weekly snapshots: Keep last N weeks (default: 12 weeks = 12 snapshots)
   - Monthly snapshots: Keep last N months (default: 12 months = 12 snapshots)

2. **GFS (Grandfather-Father-Son) Retention**
   - Son (Hourly): Keep last X hours
   - Father (Daily): Keep last Y days
   - Grandfather (Weekly/Monthly): Keep last Z weeks/months

3. **Count-Based Retention**
   - Keep maximum N most recent snapshots
   - Delete oldest when limit is approached

#### 3.2.3 Cleanup Process

1. Load retention configuration for each file share
2. Authenticate to Azure Storage using Managed Identity
3. For each configured file share:
   - List all existing snapshots using `GetSharesAsync(ShareTraits.All, ShareStates.Snapshots)`
   - Parse snapshot metadata and timestamps
   - Apply retention policy to determine snapshots to delete
   - Ensure minimum retention count (default: 24 snapshots)
   - Delete obsolete snapshots using `ShareClient.WithSnapshot(timestamp).DeleteAsync()`
   - Log deletions with snapshot timestamp and age
4. Verify total snapshot count is below threshold
5. Report metrics (snapshots deleted, remaining count, execution time)

#### 3.2.4 Safety Limits

```csharp
// Configuration limits
MaxSnapshotsPerShare = 200           // Azure limit (hard limit)
MaxSnapshotsThreshold = 190          // Trigger threshold (configurable)
MinRetainedSnapshots = 24            // Minimum to always keep (configurable)
EmergencyCleanupThreshold = 195      // Emergency cleanup trigger
```

### 3.3 Configuration Management

#### 3.3.1 Configuration Storage

**Primary Option**: JSON configuration stored in Azure Blob Storage
- **Advantages**: 
  - Easy to update without redeployment
  - Version control through blob versioning
  - Can be managed via Azure Portal or CLI
  - Supports large configurations

**Alternative Option**: Azure App Configuration
- **Advantages**: 
  - Built-in configuration management
  - Feature flags support
  - Configuration versioning and labeling
  - Key Vault references for secrets

#### 3.3.2 Configuration Schema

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
  "schedules": {
    "snapshotCreation": "0 0 * * * *",  // Every hour
    "snapshotCleanup": "0 0 2 * * *"    // Daily at 2 AM
  },
  "fileShares": [
    {
      "storageAccountName": "mystorageaccount",
      "fileShareName": "myfileshare",
      "enabled": true,
      "retentionPolicy": {
        "type": "gfs",  // Options: "gfs", "time-based", "count-based"
        "hourly": {
          "enabled": true,
          "retainCount": 48
        },
        "daily": {
          "enabled": true,
          "retainCount": 30
        },
        "weekly": {
          "enabled": true,
          "retainCount": 12
        },
        "monthly": {
          "enabled": true,
          "retainCount": 12
        }
      },
      "snapshotMetadata": {
        "department": "IT",
        "environment": "production",
        "customTag1": "value1"
      },
      "alerting": {
        "enabled": true,
        "snapshotFailureAlert": true,
        "thresholdWarningPercent": 90
      }
    },
    {
      "storageAccountName": "mystorageaccount2",
      "fileShareName": "datafileshare",
      "enabled": true,
      "retentionPolicy": {
        "type": "time-based",
        "retentionHours": 168  // 7 days
      }
    }
  ]
}
```

### 3.4 Core Library Design

The solution should have a clean separation between Azure Function triggers and business logic.

#### 3.4.1 Library Project Structure

```
AzureFileShare.SnapshotManager/
├── Models/
│   ├── FileShareConfiguration.cs
│   ├── RetentionPolicy.cs
│   ├── SnapshotMetadata.cs
│   └── SnapshotResult.cs
├── Services/
│   ├── IFileShareClientFactory.cs
│   ├── FileShareClientFactory.cs
│   ├── ISnapshotManager.cs
│   ├── SnapshotManager.cs
│   ├── IRetentionPolicyEvaluator.cs
│   ├── RetentionPolicyEvaluator.cs
│   └── IConfigurationProvider.cs
├── Policies/
│   ├── GfsRetentionPolicy.cs
│   ├── TimeBasedRetentionPolicy.cs
│   └── CountBasedRetentionPolicy.cs
└── Extensions/
    └── ShareClientExtensions.cs
```

#### 3.4.2 Key Interfaces

```csharp
public interface ISnapshotManager
{
    Task<SnapshotResult> CreateSnapshotAsync(
        FileShareConfiguration config, 
        CancellationToken cancellationToken = default);
    
    Task<int> GetSnapshotCountAsync(
        FileShareConfiguration config, 
        CancellationToken cancellationToken = default);
    
    Task<IEnumerable<ShareSnapshotInfo>> ListSnapshotsAsync(
        FileShareConfiguration config, 
        CancellationToken cancellationToken = default);
    
    Task<CleanupResult> CleanupSnapshotsAsync(
        FileShareConfiguration config, 
        CancellationToken cancellationToken = default);
}

public interface IFileShareClientFactory
{
    ShareClient CreateShareClient(
        string storageAccountName, 
        string fileShareName);
    
    ShareServiceClient CreateShareServiceClient(
        string storageAccountName);
}
```

## 4. Authentication & Identity

### 4.1 Managed Identity Strategy

#### 4.1.1 Authentication Flow

```
┌─────────────────────┐
│  Azure Function     │
│  (System or User    │
│  Assigned MI)       │
└──────────┬──────────┘
           │
           │ 1. Request token
           │    for storage.azure.com
           ▼
┌─────────────────────┐
│  Azure AD           │
│  (Microsoft Entra)  │
└──────────┬──────────┘
           │
           │ 2. Returns OAuth token
           ▼
┌─────────────────────┐
│  DefaultAzure       │
│  Credential         │
└──────────┬──────────┘
           │
           │ 3. Authenticates
           ▼
┌─────────────────────┐
│  ShareClient        │
│  (Azure SDK)        │
└──────────┬──────────┘
           │
           │ 4. Creates/deletes snapshots
           ▼
┌─────────────────────┐
│  Azure File Share   │
└─────────────────────┘
```

#### 4.1.2 Managed Identity Types

**Development Environment**:
- Use `DefaultAzureCredential` which includes:
  - Visual Studio credential
  - Azure CLI credential
  - Azure PowerShell credential
  - Environment variables

**Production Environment**:
- **Option 1**: System-assigned Managed Identity (recommended for single function app)
- **Option 2**: User-assigned Managed Identity (recommended for multiple function apps or shared identity)

#### 4.1.3 Managed Identity Configuration

**For System-Assigned MI**:
```csharp
var credential = new DefaultAzureCredential();
var shareClient = new ShareClient(
    new Uri($"https://{accountName}.file.core.windows.net/{shareName}"),
    credential,
    new ShareClientOptions
    {
        ShareTokenIntent = ShareTokenIntent.Backup
    });
```

**For User-Assigned MI** (when hosted):
```csharp
var credential = new DefaultAzureCredential(
    new DefaultAzureCredentialOptions
    {
        ManagedIdentityClientId = Environment.GetEnvironmentVariable("MANAGED_IDENTITY_CLIENT_ID")
    });
```

**Local Development**:
```csharp
// Automatically uses Visual Studio or Azure CLI credentials
var credential = new DefaultAzureCredential();
```

### 4.2 Required Azure RBAC Permissions

The Managed Identity requires the following role assignments on each Storage Account:

| Role | Scope | Purpose |
|------|-------|---------|
| **Storage File Data SMB Share Contributor** | Storage Account or File Share | Create and delete snapshots, read/write file share data |

**Alternative Roles** (if more granular control is needed):
- **Storage File Data Privileged Contributor**: For elevated permissions including snapshot management
- **Storage Blob Data Contributor**: If configuration is stored in Blob Storage

#### 4.2.1 Role Assignment Commands

**Azure CLI**:
```bash
# Get the Function App's Managed Identity principal ID
PRINCIPAL_ID=$(az functionapp identity show \
    --name <function-app-name> \
    --resource-group <resource-group> \
    --query principalId -o tsv)

# Assign role to storage account
az role assignment create \
    --assignee $PRINCIPAL_ID \
    --role "Storage File Data SMB Share Contributor" \
    --scope "/subscriptions/<subscription-id>/resourceGroups/<rg>/providers/Microsoft.Storage/storageAccounts/<storage-account>"
```

**Azure PowerShell**:
```powershell
$principalId = (Get-AzFunctionApp -ResourceGroupName <rg> -Name <function-app>).Identity.PrincipalId

New-AzRoleAssignment `
    -ObjectId $principalId `
    -RoleDefinitionName "Storage File Data SMB Share Contributor" `
    -Scope "/subscriptions/<subscription-id>/resourceGroups/<rg>/providers/Microsoft.Storage/storageAccounts/<storage-account>"
```

### 4.3 Security Considerations

#### 4.3.1 Network Security

- **Virtual Network Integration**: Enable VNet integration for Function App to access storage accounts via private endpoints
- **Service Endpoints**: Configure storage accounts to allow access only from function app subnet
- **Firewall Rules**: Restrict storage account access to specific IP ranges or VNets

#### 4.3.2 Application Settings Security

**Secure Configuration**:
- Store sensitive settings in **Azure Key Vault**
- Use Key Vault references in Application Settings:
  ```
  @Microsoft.KeyVault(SecretUri=https://<vault-name>.vault.azure.net/secrets/<secret-name>/)
  ```

**Required Application Settings**:
```bash
# Managed Identity Configuration (if user-assigned)
MANAGED_IDENTITY_CLIENT_ID=<client-id-of-user-assigned-identity>

# Configuration Storage
CONFIG_STORAGE_ACCOUNT=<storage-account-for-config>
CONFIG_CONTAINER_NAME=snapshot-config
CONFIG_BLOB_NAME=fileshare-config.json

# Optional: Application Insights
APPLICATIONINSIGHTS_CONNECTION_STRING=<connection-string>

# Optional: Key Vault reference
CONFIG_ENCRYPTION_KEY=@Microsoft.KeyVault(SecretUri=https://...)
```

#### 4.3.3 Least Privilege Principle

- Grant minimum required permissions
- Use separate identities for different environments (dev, staging, prod)
- Regularly audit role assignments
- Implement conditional access policies for production identities

## 5. Configuration & Settings

### 5.1 Application Configuration

#### 5.1.1 Function App Settings

| Setting | Value | Purpose |
|---------|-------|---------|
| `FUNCTIONS_WORKER_RUNTIME` | `dotnet-isolated` | Enable .NET isolated worker |
| `FUNCTIONS_EXTENSION_VERSION` | `~4` | Functions runtime version |
| `WEBSITE_RUN_FROM_PACKAGE` | `1` | Run from deployment package |
| `CONFIG_SOURCE` | `BlobStorage` or `AppConfiguration` | Configuration source type |
| `CONFIG_STORAGE_ACCOUNT` | Storage account name | Where config JSON is stored |
| `CONFIG_CONTAINER_NAME` | Container name | Config blob container |
| `CONFIG_BLOB_NAME` | Blob name | Config file name |
| `MANAGED_IDENTITY_CLIENT_ID` | Client ID (optional) | User-assigned MI client ID |
| `MAX_SNAPSHOTS_THRESHOLD` | `190` | Global snapshot threshold |
| `MIN_RETAINED_SNAPSHOTS` | `24` | Global minimum retention |

#### 5.1.2 Timer Trigger Configuration

**Snapshot Creation CRON**:
```csharp
[Function("CreateSnapshot")]
public async Task Run(
    [TimerTrigger("%SnapshotCreationSchedule%")] TimerInfo timer,
    FunctionContext context)
{
    // Default: "0 0 * * * *" (every hour at minute 0)
    // Can be overridden via app setting: SnapshotCreationSchedule
}
```

**Snapshot Cleanup CRON**:
```csharp
[Function("CleanupSnapshots")]
public async Task Run(
    [TimerTrigger("%SnapshotCleanupSchedule%")] TimerInfo timer,
    FunctionContext context)
{
    // Default: "0 0 2 * * *" (daily at 2:00 AM)
    // Can be overridden via app setting: SnapshotCleanupSchedule
}
```

**CRON Expression Examples**:
```
"0 0 * * * *"        # Every hour
"0 */2 * * * *"      # Every 2 hours
"0 0 */4 * * *"      # Every 4 hours
"0 30 2 * * *"       # Daily at 2:30 AM
"0 0 2 * * 0"        # Weekly on Sunday at 2:00 AM
"0 0 2 1 * *"        # Monthly on the 1st at 2:00 AM
```

### 5.2 Retention Policy Configuration

#### 5.2.1 GFS (Grandfather-Father-Son) Policy

Most recommended for production scenarios:

```json
{
  "retentionPolicy": {
    "type": "gfs",
    "hourly": {
      "enabled": true,
      "retainCount": 48,
      "description": "Keep last 48 hours of hourly snapshots"
    },
    "daily": {
      "enabled": true,
      "retainCount": 30,
      "retainAtHour": 0,
      "description": "Keep daily snapshot from midnight for last 30 days"
    },
    "weekly": {
      "enabled": true,
      "retainCount": 12,
      "retainOnDayOfWeek": "Sunday",
      "retainAtHour": 0,
      "description": "Keep Sunday midnight snapshot for last 12 weeks"
    },
    "monthly": {
      "enabled": true,
      "retainCount": 12,
      "retainOnDayOfMonth": 1,
      "retainAtHour": 0,
      "description": "Keep 1st day of month snapshot for last 12 months"
    }
  }
}
```

**Total Snapshots with GFS** (48h + 30d + 12w + 12m = ~102 snapshots maximum)

#### 5.2.2 Time-Based Policy

Simple retention based on snapshot age:

```json
{
  "retentionPolicy": {
    "type": "time-based",
    "retentionHours": 168,
    "description": "Keep all snapshots for 7 days (168 hours)"
  }
}
```

#### 5.2.3 Count-Based Policy

Simple retention based on snapshot count:

```json
{
  "retentionPolicy": {
    "type": "count-based",
    "maxSnapshots": 100,
    "description": "Keep last 100 snapshots, delete oldest"
  }
}
```

### 5.3 Monitoring & Alerting Configuration

```json
{
  "monitoring": {
    "applicationInsights": {
      "enabled": true,
      "instrumentationKey": "@Microsoft.KeyVault(...)",
      "logLevel": "Information",
      "trackDependencies": true,
      "trackExceptions": true
    },
    "metrics": {
      "customMetrics": [
        "SnapshotsCreated",
        "SnapshotsDeleted",
        "SnapshotCount",
        "ExecutionDurationMs",
        "FailureCount"
      ]
    },
    "alerting": {
      "enabled": true,
      "actionGroupId": "/subscriptions/.../actionGroups/...",
      "alerts": [
        {
          "name": "SnapshotLimitApproaching",
          "threshold": 180,
          "severity": "Warning"
        },
        {
          "name": "SnapshotCreationFailed",
          "severity": "Error"
        },
        {
          "name": "SnapshotLimitCritical",
          "threshold": 195,
          "severity": "Critical"
        }
      ]
    }
  }
}
```

## 6. Deployment & DevOps

### 6.1 Project Structure

```
AzureFileShareSnapshots/
├── src/
│   ├── AzureFileShare.SnapshotManager/          # Core library
│   │   ├── AzureFileShare.SnapshotManager.csproj
│   │   ├── Models/
│   │   ├── Services/
│   │   ├── Policies/
│   │   └── Extensions/
│   │
│   └── AzureFileShare.Functions/                # Function App
│       ├── AzureFileShare.Functions.csproj
│       ├── Functions/
│       │   ├── CreateSnapshotFunction.cs
│       │   └── CleanupSnapshotFunction.cs
│       ├── host.json
│       ├── local.settings.json
│       └── Properties/
│           └── launchSettings.json
│
├── tests/
│   ├── AzureFileShare.SnapshotManager.Tests/
│   └── AzureFileShare.Functions.Tests/
│
├── config/
│   └── fileshare-config.json                    # Sample configuration
│
├── deployment/
│   ├── bicep/
│   │   ├── main.bicep                           # Main Bicep template
│   │   ├── function-app.bicep
│   │   ├── storage.bicep
│   │   └── monitoring.bicep
│   └── scripts/
│       ├── deploy.ps1
│       └── deploy.sh
│
├── .github/
│   └── workflows/
│       └── deploy.yml                           # GitHub Actions CI/CD
│
├── README.md
└── REQUIREMENTS.md                              # This document
```

### 6.2 local.settings.json (for local development)

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "UseDevelopmentStorage=true",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    "FUNCTIONS_EXTENSION_VERSION": "~4",
    "CONFIG_SOURCE": "BlobStorage",
    "CONFIG_STORAGE_ACCOUNT": "devstorageaccount",
    "CONFIG_CONTAINER_NAME": "snapshot-config",
    "CONFIG_BLOB_NAME": "fileshare-config.json",
    "SnapshotCreationSchedule": "0 */5 * * * *",
    "SnapshotCleanupSchedule": "0 0 * * * *",
    "MAX_SNAPSHOTS_THRESHOLD": "190",
    "MIN_RETAINED_SNAPSHOTS": "24"
  }
}
```

### 6.3 Deployment Considerations

#### 6.3.1 Infrastructure as Code (Bicep/ARM)

**Required Resources**:
1. Function App (Flex Consumption, Linux)
2. Storage Account (for function app storage)
3. Application Insights
4. Storage Account(s) with File Shares
5. Configuration storage (Blob or App Configuration)
6. Role Assignments (Managed Identity permissions)

#### 6.3.2 CI/CD Pipeline

**Build Steps**:
1. Restore NuGet packages
2. Build solution (library + function app)
3. Run unit tests
4. Run integration tests (optional)
5. Publish function app
6. Create deployment package

**Deploy Steps**:
1. Deploy infrastructure (Bicep)
2. Enable Managed Identity on Function App
3. Assign RBAC roles to Managed Identity
4. Upload configuration to config storage
5. Deploy function app code
6. Verify deployment with smoke tests

### 6.4 Environment Strategy

| Environment | Purpose | Snapshot Schedule | Retention |
|-------------|---------|-------------------|-----------|
| **Development** | Testing and debugging | Every 5 minutes | 1 hour (12 snapshots) |
| **Staging** | Pre-production validation | Every hour | 1 day (24 snapshots) |
| **Production** | Live system | Every hour | GFS (48h + 30d + 12w + 12m) |

## 7. Error Handling & Resilience

### 7.1 Error Scenarios

| Error Scenario | Handling Strategy | Recovery Action |
|----------------|-------------------|-----------------|
| **Storage account unreachable** | Retry with exponential backoff | Alert after 3 retries |
| **Authentication failure** | Log error, check MI permissions | Alert immediately |
| **Snapshot limit reached** | Skip creation, trigger emergency cleanup | Alert critical |
| **Configuration missing/invalid** | Use default configuration, log warning | Continue with defaults |
| **Transient network error** | Retry up to 3 times | Log and continue |
| **Permission denied** | Log error, check RBAC | Alert immediately |

### 7.2 Retry Policy

```csharp
var retryPolicy = new RetryPolicy
{
    MaxRetries = 3,
    RetryDelaySeconds = 5,
    RetryStrategy = RetryStrategy.Exponential, // 5s, 10s, 20s
    RetryOn = new[]
    {
        HttpStatusCode.RequestTimeout,
        HttpStatusCode.ServiceUnavailable,
        HttpStatusCode.TooManyRequests
    }
};
```

### 7.3 Circuit Breaker Pattern

Implement circuit breaker for storage account connectivity:
- **Closed**: Normal operation
- **Open**: After 5 consecutive failures, stop attempting for 5 minutes
- **Half-Open**: After cooldown, try one request to test recovery

### 7.4 Logging & Telemetry

#### 7.4.1 Structured Logging

```csharp
_logger.LogInformation(
    "Snapshot created for {StorageAccount}/{FileShare}. " +
    "SnapshotId: {SnapshotId}, Duration: {Duration}ms, Count: {Count}",
    storageAccount, fileShare, snapshotId, duration, snapshotCount);

_logger.LogWarning(
    "Snapshot count {Count} approaching limit for {StorageAccount}/{FileShare}. " +
    "Threshold: {Threshold}",
    count, storageAccount, fileShare, threshold);

_logger.LogError(
    exception,
    "Failed to create snapshot for {StorageAccount}/{FileShare}. " +
    "Attempt: {Attempt}/{MaxAttempts}",
    storageAccount, fileShare, attempt, maxAttempts);
```

#### 7.4.2 Application Insights Metrics

**Custom Metrics**:
- `SnapshotCreated`: Counter (incremented per snapshot)
- `SnapshotDeleted`: Counter (incremented per deleted snapshot)
- `SnapshotCount`: Gauge (current count per file share)
- `SnapshotCreationDuration`: Histogram (execution time)
- `SnapshotCleanupDuration`: Histogram (execution time)
- `FailureRate`: Gauge (failures per hour)

**Custom Dimensions**:
- StorageAccount
- FileShare
- RetentionPolicyType
- Environment
- FunctionName

## 8. Testing Strategy

### 8.1 Unit Tests

**Coverage Requirements**:
- Retention policy calculations: 100%
- Snapshot metadata parsing: 100%
- Configuration validation: 100%
- Error handling paths: 90%+

**Test Scenarios**:
- GFS retention correctly identifies snapshots to keep/delete
- Time-based retention handles timezone correctly
- Count-based retention maintains minimum snapshots
- Configuration loading handles missing/invalid values
- Client factory creates correctly authenticated clients

### 8.2 Integration Tests

**Test Scenarios**:
- Create snapshot on real Azure File Share (test environment)
- List snapshots with various filters
- Delete specific snapshots
- Managed Identity authentication works correctly
- Configuration loads from Blob Storage

### 8.3 End-to-End Tests

**Test Scenarios**:
- Full snapshot creation workflow
- Full cleanup workflow with retention policy
- Emergency cleanup when approaching limit
- Multiple file shares processed correctly
- Error handling and retries work as expected

## 9. Operational Considerations

### 9.1 Monitoring Checklist

- [ ] Application Insights enabled
- [ ] Custom metrics logged
- [ ] Alerts configured for:
  - Snapshot creation failures
  - Approaching snapshot limit (>180)
  - Critical snapshot limit (>195)
  - Function execution failures
  - Long execution times
- [ ] Dashboards created for:
  - Snapshot count per file share
  - Success/failure rate
  - Execution duration trends
  - Storage account health

### 9.2 Performance Considerations

#### 9.2.1 Scaling

- **Concurrent Processing**: Process multiple file shares in parallel
- **Batch Operations**: Group operations where possible
- **Throttling**: Respect Azure Storage throttling limits (see below)

#### 9.2.2 Azure Storage Limits

| Limit | Value | Impact |
|-------|-------|--------|
| **Max snapshots per share** | 200 | Hard limit, cannot exceed |
| **Snapshot operations/sec** | Limited by storage account IOPS | May need to throttle |
| **Storage account throughput** | Varies by SKU | Consider Premium storage for high-volume scenarios |

### 9.3 Cost Optimization

#### 9.3.1 Snapshot Storage Costs

- Snapshots only store changed data (incremental)
- Cost is based on unique data in snapshots
- More frequent snapshots = potentially more unique data
- Retention policy directly impacts cost

**Cost Estimation**:
```
Daily Change Rate: 5% of 1TB = 50GB
Hourly Snapshots: 48 × 50GB = 2.4TB (worst case, overlapping changes)
Daily Snapshots: 30 × 50GB = 1.5TB
Weekly Snapshots: 12 × 50GB = 600GB
Monthly Snapshots: 12 × 50GB = 600GB

GFS Total (approx): 2.4TB + 1.5TB + 600GB + 600GB = ~5TB snapshot storage
```

#### 9.3.2 Function App Costs

- **Flex Consumption**: Pay per execution + active instance time
- **Expected Monthly Executions**:
  - Snapshot creation: 24 executions/day × 30 days = 720 executions
  - Cleanup: 1 execution/day × 30 days = 30 executions
  - Total: ~750 executions/month
- **Execution Time**: ~5-30 seconds per execution (varies by file share count)

### 9.4 Backup & Disaster Recovery

#### 9.4.1 Configuration Backup

- Store configuration in version-controlled repository
- Enable blob versioning on configuration storage
- Maintain configuration backup in separate region

#### 9.4.2 Function App Backup

- Use deployment slots for blue/green deployments
- Maintain source code in Git repository
- Keep deployment packages in blob storage for rollback

#### 9.4.3 Snapshot Verification

Implement periodic verification:
- Verify snapshots exist for expected timeframes
- Test snapshot restore process quarterly
- Document restore procedures

## 10. Limits & Constraints Summary

### 10.1 Azure Platform Limits

| Component | Limit | Notes |
|-----------|-------|-------|
| **File Share Snapshots** | 200 per share | Hard limit, cannot be increased |
| **File Share Size** | Up to 100 TiB | Premium file shares |
| **Snapshot Storage** | Incremental only | Only changed blocks stored |
| **Flex Consumption Instances** | Up to 1000 | Max scale-out |
| **Timer Trigger Execution** | Once per schedule | Guaranteed at-least-once |

### 10.2 Solution-Specific Limits

| Setting | Default | Configurable | Max Recommended |
|---------|---------|--------------|-----------------|
| **Max Snapshot Threshold** | 190 | Yes | 195 |
| **Min Retained Snapshots** | 24 | Yes | 48 |
| **Emergency Cleanup Threshold** | 195 | Yes | 198 |
| **Retry Attempts** | 3 | Yes | 5 |
| **Concurrent File Shares** | 10 | Yes | 50 |

## 11. Security Best Practices

### 11.1 Identity & Access

- ✅ Use Managed Identity (no keys/secrets)
- ✅ Assign minimum required RBAC permissions
- ✅ Use separate identities per environment
- ✅ Enable audit logging on storage accounts
- ✅ Implement conditional access policies

### 11.2 Network Security

- ✅ Enable VNet integration for Function App
- ✅ Use private endpoints for storage accounts
- ✅ Restrict storage account to VNet/subnet
- ✅ Disable public access to storage accounts
- ✅ Use Azure Firewall for outbound traffic control

### 11.3 Data Protection

- ✅ Enable soft delete on file shares (if supported)
- ✅ Enable versioning on configuration blobs
- ✅ Encrypt configuration with customer-managed keys (optional)
- ✅ Implement access logging and monitoring
- ✅ Regular security reviews and audits

### 11.4 Compliance

- Document retention policies for compliance requirements
- Maintain audit trail of snapshot creation/deletion
- Implement legal hold capabilities if required
- Review data residency requirements

## 12. Future Enhancements

### 12.1 Potential Features

- **Multi-region support**: Replicate snapshots across regions
- **Snapshot tagging**: Advanced metadata and search
- **Restore automation**: Automated snapshot restore on demand
- **Compression**: Compress snapshot metadata for analysis
- **ML-based retention**: Use AI to optimize retention policies based on usage patterns
- **Dashboard**: Custom web dashboard for snapshot visualization
- **API**: REST API for snapshot management
- **Notification**: Teams/Slack notifications for snapshot events
- **Health checks**: Periodic validation of snapshot integrity

### 12.2 Integration Opportunities

- **Azure Monitor Workbooks**: Custom visualization
- **Azure DevOps**: Integrate with release pipelines
- **Logic Apps**: Orchestrate complex workflows
- **Event Grid**: Publish events for snapshot operations
- **Azure Policy**: Enforce snapshot policies across organization

## 13. Success Criteria

### 13.1 Functional Success

- ✅ Snapshots created hourly for all configured file shares
- ✅ Snapshot count never exceeds 195 per file share
- ✅ Retention policies correctly applied
- ✅ Configuration changes applied without redeployment
- ✅ Errors handled gracefully with appropriate logging

### 13.2 Performance Success

- ✅ Snapshot creation completes within 30 seconds per file share
- ✅ Cleanup completes within 2 minutes for 100 snapshots
- ✅ Function executions scale to handle 50+ file shares
- ✅ 99.9% success rate for snapshot operations

### 13.3 Operational Success

- ✅ Zero manual intervention required for normal operations
- ✅ Alerts fire correctly for threshold violations
- ✅ Monitoring dashboards provide clear visibility
- ✅ Recovery procedures documented and tested
- ✅ Cost remains predictable and within budget

## 14. References & Resources

### 14.1 Official Documentation

- [Azure File Share Snapshots](https://learn.microsoft.com/en-us/azure/storage/files/storage-snapshots-files)
- [Azure Files Backup Support Matrix](https://learn.microsoft.com/en-us/azure/backup/azure-file-share-support-matrix)
- [Azure.Storage.Files.Shares SDK](https://learn.microsoft.com/en-us/dotnet/api/azure.storage.files.shares)
- [Azure Functions Flex Consumption](https://learn.microsoft.com/en-us/azure/azure-functions/flex-consumption-plan)
- [Managed Identities for Azure Resources](https://learn.microsoft.com/en-us/entra/identity/managed-identities-azure-resources/overview)
- [Azure Functions .NET Isolated Worker](https://learn.microsoft.com/en-us/azure/azure-functions/dotnet-isolated-process-guide)

### 14.2 Code Samples

- [ShareClient.CreateSnapshot](https://learn.microsoft.com/en-us/dotnet/api/azure.storage.files.shares.shareclient.createsnapshot)
- [Azure Functions Timer Trigger](https://learn.microsoft.com/en-us/azure/azure-functions/functions-bindings-timer)
- [DefaultAzureCredential](https://learn.microsoft.com/en-us/dotnet/api/azure.identity.defaultazurecredential)

### 14.3 Best Practices

- [Azure Storage Best Practices](https://learn.microsoft.com/en-us/azure/storage/common/storage-performance-checklist)
- [Azure Functions Best Practices](https://learn.microsoft.com/en-us/azure/azure-functions/functions-best-practices)
- [Azure Security Best Practices](https://learn.microsoft.com/en-us/azure/security/fundamentals/best-practices-and-patterns)

---

## Document Version

- **Version**: 1.0
- **Last Updated**: 2024
- **Author**: GitHub Copilot
- **Status**: Draft for Review

## Approval & Sign-off

| Role | Name | Date | Signature |
|------|------|------|-----------|
| Technical Architect | | | |
| Security Reviewer | | | |
| DevOps Lead | | | |
| Product Owner | | | |

---

**End of Requirements Document**
