# Azure File Share Snapshot Manager

A production-ready Azure Functions application that automates hourly snapshot management for Azure File Shares with intelligent retention policies.

## 🚀 Quick Start

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local)
- Azure subscription with Storage Account & File Share
- [Azure CLI](https://aka.ms/installazurecliwindows) (for authentication)

### Local Development Setup

1. **Clone the repository**
   ```bash
   git clone <your-repo-url>
   cd StorageManager/src
   ```

2. **Run the automated setup script**
   ```powershell
   .\Setup-LocalDevelopment.ps1
   ```
   This script will:
   - Verify Azure CLI installation
   - Authenticate you to Azure
   - Configure storage account access
   - Assign required RBAC roles
   - Create sample configuration

3. **Configure your file shares**
   ```bash
   # Copy the sample configuration
   cp config/fileshare-config.sample.json config/fileshare-config.json
   
   # Edit with your actual storage account and file share names
   notepad config/fileshare-config.json
   ```

4. **Run locally**
   ```bash
   cd Azure.Demos.StorageManager
   func start
   ```

### Manual Setup

If you prefer manual setup, see [Azure.Demos.StorageManager/readme.md](Azure.Demos.StorageManager/readme.md) for detailed instructions.

## 📖 Documentation

| Document | Description |
|----------|-------------|
| [README.md](Azure.Demos.StorageManager/readme.md) | Complete user guide with architecture, configuration, and deployment |
| [REQUIREMENTS.md](REQUIREMENTS.md) | Detailed technical requirements and specifications |
| [TROUBLESHOOTING.md](TROUBLESHOOTING.md) | Common issues and solutions |
| [SECURITY-REVIEW.md](SECURITY-REVIEW.md) | Security scan results and code quality review |

## 🎯 Features

- ✅ **Automated Hourly Snapshots** - Configurable schedule (default: hourly)
- ✅ **Intelligent Retention** - GFS, time-based, or count-based policies
- ✅ **Multi-Share Management** - Manage multiple storage accounts & file shares
- ✅ **Emergency Cleanup** - Prevents exceeding Azure's 200 snapshot limit
- ✅ **Managed Identity Auth** - Secure, keyless authentication
- ✅ **Application Insights** - Comprehensive logging and monitoring
- ✅ **Safety Mechanisms** - Minimum retention guarantees

## 🏗️ Architecture

Two timer-triggered Azure Functions:

1. **CreateSnapshotFunction** - Creates snapshots on schedule (default: hourly)
2. **CleanupSnapshotFunction** - Removes old snapshots based on retention policy (default: daily)

## ⚙️ Configuration

Configuration is stored in JSON format and supports:

- **Local Development**: `config/fileshare-config.json` (gitignored)
- **Production**: Azure Blob Storage (runtime loaded)

### Example Configuration

```json
{
  "version": "1.0",
  "globalSettings": {
    "maxSnapshotsThreshold": 190,
    "minRetainedSnapshots": 24
  },
  "fileShares": [
    {
      "storageAccountName": "mystorageaccount",
      "fileShareName": "myfileshare",
      "enabled": true,
      "retentionPolicy": {
        "type": "gfs",
        "hourly": { "enabled": true, "retainCount": 48 },
        "daily": { "enabled": true, "retainCount": 30 },
        "weekly": { "enabled": true, "retainCount": 12 },
        "monthly": { "enabled": true, "retainCount": 12 }
      }
    }
  ]
}
```

See [full configuration documentation](Azure.Demos.StorageManager/readme.md#configuration-file-format).

## 🔒 Security

- ✅ No credentials in source code
- ✅ Managed Identity for Azure authentication
- ✅ OAuth/Azure AD for storage access
- ✅ RBAC-based access control
- ✅ All sensitive files gitignored

Required RBAC Roles:
- `Storage File Data Privileged Contributor` (on storage accounts)
- `Storage Blob Data Reader` (if using blob configuration)

## 🧪 Testing

```bash
# Run unit tests
dotnet test
```

The solution includes comprehensive unit tests for:
- Configuration serialization
- Retention policy evaluation
- Snapshot management operations

## 🚢 Deployment

Deploy to Azure Functions Flex Consumption plan (Linux):

```bash
# Using Azure CLI
az functionapp create \
  --name <function-app-name> \
  --resource-group <resource-group> \
  --storage-account <storage-account> \
  --runtime dotnet-isolated \
  --functions-version 4 \
  --os-type Linux

# Publish
func azure functionapp publish <function-app-name>
```

See [deployment documentation](Azure.Demos.StorageManager/readme.md#deployment) for complete instructions.

## 📊 Monitoring

The application integrates with Application Insights for:
- Snapshot creation/deletion events
- Error tracking and diagnostics
- Performance metrics
- Custom telemetry

Sample Kusto queries included in [README](Azure.Demos.StorageManager/readme.md#monitoring-and-logging).

## 🛠️ Troubleshooting

Common issues:

- **Authentication errors**: See [TROUBLESHOOTING.md](TROUBLESHOOTING.md#authentication-issues)
- **Configuration issues**: See [TROUBLESHOOTING.md](TROUBLESHOOTING.md#configuration-issues)
- **Snapshot limits**: See [TROUBLESHOOTING.md](TROUBLESHOOTING.md#snapshot-limit-issues)

## 📦 Project Structure

```
src/
├── Azure.Demos.StorageManager/              # Azure Functions project
│   ├── CreateSnapshotFunction.cs
│   ├── CleanupSnapshotFunction.cs
│   └── Program.cs
├── Azure.Demos.StorageManager.Core/         # Business logic library
│   ├── Services/
│   ├── Models/
│   └── Policies/
├── Azure.Demos.StorageManager.Core.Tests/   # Unit tests
├── config/                                   # Configuration files
│   └── fileshare-config.sample.json
└── Setup-LocalDevelopment.ps1               # Automated setup script
```

## 🤝 Contributing

This is a demo project. Feel free to use it as a starting point for your own implementations.

## 📄 License

See LICENSE file for details.

## 🔗 Learn More

- [Azure Files Snapshots](https://learn.microsoft.com/azure/storage/files/storage-snapshots-files)
- [Azure Functions](https://learn.microsoft.com/azure/azure-functions/)
- [Azure Storage SDK for .NET](https://learn.microsoft.com/dotnet/api/overview/azure/storage.files.shares-readme)
- [Managed Identity](https://learn.microsoft.com/azure/active-directory/managed-identities-azure-resources/overview)

---

**Status**: ✅ Production Ready | 🔒 Security Reviewed | 📚 Fully Documented
