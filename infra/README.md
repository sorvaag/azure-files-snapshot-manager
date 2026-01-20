# Azure File Share Snapshot Manager - Infrastructure Deployment

This folder contains Bicep templates for deploying the Azure File Share Snapshot Manager infrastructure.

## Architecture

The deployment creates the following resources:

- **Azure Function App** (Flex Consumption Plan, Linux)
- **Storage Account** for Function App runtime
- **Storage Account** for configuration storage
- **Application Insights** for monitoring and telemetry
- **Log Analytics Workspace** for log aggregation
- **Managed Identity** (System or User-Assigned) for secure authentication
- **RBAC Role Assignments** for accessing storage accounts

Notes:
- The Function App uses **Managed Identity** for all storage access (no connection strings).
- The Function runtime storage account is accessed via **Blob/Queue Data Contributor** roles.

## Prerequisites

1. Azure CLI installed and authenticated
2. Bicep CLI installed (or use Azure CLI which includes Bicep)
3. Contributor access to the target subscription/resource group

## Quick Start

### Deploy to Development

```powershell
# Step 1: Create resource group
az group create --name rg-snapshot-manager-dev --location australiaeast

# Step 2: Deploy infrastructure (from infra directory)
cd infra
az deployment group create `
  --resource-group rg-snapshot-manager-dev `
  --template-file main.bicep `
  --parameters parameters/dev.bicepparam

# Step 3: Assign yourself Storage Blob Data Contributor role for config upload
$currentUser = az ad signed-in-user show --query id -o tsv
az role assignment create `
  --assignee $currentUser `
  --role "Storage Blob Data Contributor" `
  --scope "/subscriptions/f56cf141-6f2d-404b-b9c7-e18ae2ad4fde/resourceGroups/rg-snapshot-manager-dev/providers/Microsoft.Storage/storageAccounts/<CONFIG_STORAGE_ACCOUNT_NAME>"

# Step 4: Upload configuration file
az storage blob upload `
  --account-name <CONFIG_STORAGE_ACCOUNT_NAME> `
  --container-name snapshot-config `
  --name fileshare-config.json `
  --file ..\src\Azure.Demos.StorageManager\config\fileshare-config.json `
  --auth-mode login `
  --overwrite

# Step 5: Deploy function app code
cd ..\src\Azure.Demos.StorageManager
func azure functionapp publish func-snapshotmgr-dev
```

**Note:** Replace `<CONFIG_STORAGE_ACCOUNT_NAME>` with the actual storage account name from the deployment outputs (e.g., `stcfgsnapshotmgrdevqcmew`).

### Deploy to Production

```powershell
# Step 1: Create resource group
az group create --name rg-snapshot-manager-prod --location australiaeast

# Step 2: Deploy infrastructure (from infra directory)
cd infra
az deployment group create `
  --resource-group rg-snapshot-manager-prod `
  --template-file main.bicep `
  --parameters parameters/prod.bicepparam

# Step 3: Assign yourself Storage Blob Data Contributor role for config upload
$currentUser = az ad signed-in-user show --query id -o tsv
az role assignment create `
  --assignee $currentUser `
  --role "Storage Blob Data Contributor" `
  --scope "/subscriptions/<SUBSCRIPTION_ID>/resourceGroups/rg-snapshot-manager-prod/providers/Microsoft.Storage/storageAccounts/<CONFIG_STORAGE_ACCOUNT_NAME>"

# Step 4: Upload configuration file
az storage blob upload `
  --account-name <CONFIG_STORAGE_ACCOUNT_NAME> `
  --container-name snapshot-config `
  --name fileshare-config.json `
  --file ..\src\Azure.Demos.StorageManager\config\fileshare-config.json `
  --auth-mode login `
  --overwrite

# Step 5: Deploy function app code
cd ..\src\Azure.Demos.StorageManager
func azure functionapp publish func-snapshotmgr-prod
```

**Note:** Replace `<SUBSCRIPTION_ID>` and `<CONFIG_STORAGE_ACCOUNT_NAME>` with actual values from the deployment outputs.

## Parameters

| Parameter | Description | Default |
|-----------|-------------|---------|
| `solutionName` | Base name for resources | Required |
| `location` | Azure region | Resource group location |
| `environment` | Environment (dev/staging/prod) | `dev` |
| `targetStorageAccountResourceIds` | Storage accounts to grant access | `[]` |
| `useUserAssignedIdentity` | Use user-assigned MI | `false` |
| `enableApplicationInsights` | Enable App Insights | `true` |
| `logAnalyticsWorkspaceId` | Existing Log Analytics | `''` (creates new) |
| `tags` | Resource tags | `{}` |

## Post-Deployment Steps

### 1. Grant Access to Target Storage Accounts

If you have existing storage accounts with file shares that need snapshot management, add their resource IDs to the `targetStorageAccountResourceIds` parameter in your parameter file:

```bicep
param targetStorageAccountResourceIds = [
  '/subscriptions/<sub-id>/resourceGroups/<rg>/providers/Microsoft.Storage/storageAccounts/<storage-name>'
]
```

Then redeploy the infrastructure, or manually assign the role:

```powershell
# Get the Function App's Managed Identity principal ID
$PRINCIPAL_ID = az functionapp identity show `
    --name func-snapshotmgr-dev `
    --resource-group rg-snapshot-manager-dev `
    --query principalId -o tsv

# Assign Storage File Data SMB Share Contributor role
az role assignment create `
    --assignee $PRINCIPAL_ID `
    --role "Storage File Data SMB Share Contributor" `
    --scope "/subscriptions/<sub-id>/resourceGroups/<rg>/providers/Microsoft.Storage/storageAccounts/<storage-name>"
```

### 2. Verify Deployment

Check the function app status:

```powershell
# View function app functions
func azure functionapp list-functions func-snapshotmgr-dev

# Check logs
func azure functionapp logstream func-snapshotmgr-dev
```

## Outputs

After deployment, you'll receive the following outputs:

| Output | Description |
|--------|-------------|
| `functionAppName` | Name of the deployed Function App |
| `functionAppResourceId` | Resource ID of the Function App |
| `functionAppHostName` | Default hostname of the Function App |
| `functionAppPrincipalId` | Principal ID of the managed identity |
| `managedIdentityClientId` | Client ID (for user-assigned MI) |
| `configStorageAccountName` | Configuration storage account name |
| `appInsightsConnectionString` | App Insights connection string |

## Deploy from VS Code

You can deploy the Bicep template directly from VS Code using either the Command Palette or the integrated terminal.

### Option A: Command Palette deployment

1. Install the Azure extensions for Resource Manager and Bicep.
2. Sign in to Azure from the VS Code Azure panel.
3. Open the Command Palette and run the **Deploy Bicep File** command.
4. Select [infra/main.bicep](infra/main.bicep).
5. Choose the target subscription and resource group.
6. When prompted for parameters, select the appropriate parameter file:
   - [infra/parameters/dev.bicepparam](infra/parameters/dev.bicepparam)
   - [infra/parameters/prod.bicepparam](infra/parameters/prod.bicepparam)

### Option B: Integrated terminal (PowerShell)

Use the VS Code terminal to run the same commands as the Quick Start section above.

## Managed Identity and Storage Access

The Function App is configured to use managed identity for all storage access:

- **Function runtime storage account**: assigned **Storage Blob Data Contributor** and **Storage Queue Data Contributor** roles
- **Configuration storage account**: assigned the following roles:
  - **Storage Blob Data Reader** (read configuration files)
  - **Storage File Data SMB Share Contributor** (manage snapshots - data plane)
  - **Storage Account Contributor** (create snapshots - control plane)
- **Target file share storage accounts**: assigned the following roles:
  - **Storage File Data SMB Share Contributor** (manage snapshots - data plane)
  - **Storage Account Contributor** (create snapshots - control plane)

## Clean Up

To remove all deployed resources:

```powershell
az group delete --name rg-snapshot-manager-dev --yes --no-wait
```

## Security Considerations

1. **Managed Identity**: The deployment uses Managed Identity for authentication - no keys or secrets are stored
2. **RBAC**: Minimum required permissions are assigned for storage access (Blob/Queue Data Contributor, Blob Data Reader, SMB Share Contributor)
3. **Network**: Consider enabling VNet integration and private endpoints for production
4. **Storage**: All storage accounts have HTTPS-only and TLS 1.2 minimum configured

## Troubleshooting

### Function App Not Starting

1. Check Application Insights for errors
2. Verify the Managed Identity has correct permissions
3. Check the configuration blob exists and is valid JSON

### Role Assignment Errors

1. Ensure you have Owner or User Access Administrator role
2. Check if the role assignment already exists
3. Verify the storage account resource ID is correct

### Configuration Not Loading

1. Verify the blob exists in the correct container
2. Check the Managed Identity has Storage Blob Data Reader role
3. Review Function App logs for detailed errors
