# Troubleshooting Guide - Azure File Share Snapshot Manager

## Authentication Issues

### Error: "Issuer validation failed. Issuer did not match"

**Symptoms:**
```
Status: 401 (Server failed to authenticate the request)
ErrorCode: InvalidAuthenticationInfo
AuthenticationErrorDetail: Issuer validation failed. Issuer did not match.
```

**Root Cause:** The Azure AD tenant of your authenticated user doesn't match the tenant where the storage account exists.

**Solutions:**

#### 1. Get Your Tenant ID and Configure It

```powershell
# Get your current tenant ID
az account show --query tenantId -o tsv

# Copy this value and add it to local.settings.json under AZURE_TENANT_ID
```

Update `local.settings.json`:
```json
{
  "Values": {
    "AZURE_TENANT_ID": "your-tenant-id-here",
    "ENABLE_CREDENTIAL_DIAGNOSTICS": "true"
  }
}
```

#### 2. Verify Storage Account Tenant

```powershell
# Check which tenant owns your storage account
az storage account show --name <your-storage-account> --query "{name:name, resourceGroup:resourceGroup, location:location}"

# Ensure it's in a subscription that belongs to your tenant
az account show --query "{subscription:name, tenantId:tenantId}"
```

#### 3. Assign Required RBAC Role

Azure Files with OAuth requires the **Storage File Data Privileged Contributor** role for snapshot operations.

```powershell
# Get your user object ID
$userObjectId = az ad signed-in-user show --query id -o tsv

# Get your subscription ID
$subscriptionId = az account show --query id -o tsv

# Replace these values
$storageAccountName = "filesharesnaps"
$resourceGroupName = "your-resource-group"

# Assign the role
az role assignment create `
  --role "Storage File Data Privileged Contributor" `
  --assignee $userObjectId `
  --scope "/subscriptions/$subscriptionId/resourceGroups/$resourceGroupName/providers/Microsoft.Storage/storageAccounts/$storageAccountName"

# Verify the assignment
az role assignment list `
  --assignee $userObjectId `
  --scope "/subscriptions/$subscriptionId/resourceGroups/$resourceGroupName/providers/Microsoft.Storage/storageAccounts/$storageAccountName" `
  --query "[].{Role:roleDefinitionName, Scope:scope}" -o table
```

**Note:** Role assignments can take 5-10 minutes to propagate. If it still doesn't work immediately, wait a few minutes and try again.

#### 4. Verify Visual Studio Authentication

1. In Visual Studio, go to **Tools > Options > Azure Service Authentication**
2. Verify you're signed in with the correct account
3. Click **Re-authenticate** if needed
4. Ensure the account matches the tenant where your storage account exists

#### 5. Use Azure CLI Authentication (Alternative)

If Visual Studio authentication continues to fail, use Azure CLI as the primary credential:

```powershell
# Sign in with Azure CLI
az login --tenant <your-tenant-id>

# Verify you're logged in
az account show

# Set the correct subscription if you have multiple
az account set --subscription <subscription-id>
```

The application will automatically use Azure CLI credentials if Visual Studio authentication fails.

#### 6. Enable Diagnostic Logging

The updated code now includes detailed diagnostic logging. Check the Function App console output for authentication flow details:

```
[INFO] Configuring credential with explicit tenant ID: xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx
[INFO] DefaultAzureCredential configured. Auth chain: AzureCLI -> VisualStudio -> ManagedIdentity
[INFO] Creating ShareClient for filesharesnaps/gfs-based-snaps
```

This will show you which credential provider is being used.

---

## Configuration Issues

### Error: "No file shares configured for snapshot management"

**Cause:** Configuration file not found or empty.

**Solution:**
1. Verify `CONFIG_LOCAL_PATH` in `local.settings.json` points to the correct file
2. Check that `config/fileshare-config.json` exists
3. Ensure the JSON is valid (use a JSON validator)

### Error: Configuration file fails to load

**Cause:** JSON syntax error or schema mismatch.

**Solution:**
```powershell
# Validate JSON syntax
Get-Content config/fileshare-config.json | ConvertFrom-Json

# If error, check for:
# - Missing commas
# - Trailing commas
# - Unquoted strings
# - Incorrect property names
```

---

## Storage Account Issues

### Error: "Storage account not found"

**Symptoms:**
```
Status: 404
ErrorCode: ResourceNotFound
```

**Solutions:**
1. Verify storage account name in `config/fileshare-config.json` is correct
2. Ensure storage account exists:
   ```powershell
   az storage account show --name <storage-account-name>
   ```
3. Check you have access to the subscription:
   ```powershell
   az account list --query "[].{Name:name, SubscriptionId:id}" -o table
   ```

### Error: "File share not found"

**Cause:** The file share name is incorrect or doesn't exist.

**Solution:**
```powershell
# List all file shares in storage account
az storage share list --account-name <storage-account-name> --query "[].name" -o table

# Create the file share if it doesn't exist
az storage share create --name <file-share-name> --account-name <storage-account-name>
```

---

## Snapshot Limit Issues

### Error: "Cannot create snapshot, limit exceeded"

**Symptoms:**
```
[WARN] Emergency cleanup triggered for storageaccount/fileshare
Current count: 195, Threshold: 195
```

**Cause:** Azure Files has a hard limit of 200 snapshots per file share.

**Solutions:**
1. Manually trigger the cleanup function
2. Adjust retention policies to be more aggressive:
   ```json
   {
     "retentionPolicy": {
       "type": "count-based",
       "maxSnapshots": 150
     }
   }
   ```
3. Delete old snapshots manually:
   ```powershell
   # List all snapshots
   az storage share list --account-name <account> --include-snapshots
   
   # Delete a specific snapshot
   az storage share delete --name <share-name> --snapshot <timestamp> --account-name <account>
   ```

---

## Permission Issues

### Required RBAC Roles

For snapshot operations, you need **ONE** of these roles:

| Role | Scope | Permissions |
|------|-------|-------------|
| **Storage File Data Privileged Contributor** | Storage Account | Full control including snapshots |
| **Storage File Data SMB Share Elevated Contributor** | File Share | Elevated permissions including snapshots |
| **Owner** | Storage Account | Full control (not recommended for production) |

**Check your current roles:**
```powershell
# Check your roles on the storage account
$userObjectId = az ad signed-in-user show --query id -o tsv
$storageAccountId = az storage account show --name <account-name> --resource-group <rg-name> --query id -o tsv

az role assignment list --assignee $userObjectId --scope $storageAccountId --query "[].{Role:roleDefinitionName}" -o table
```

---

## Local Development Checklist

Before debugging locally, ensure:

- [ ] You're signed in to Azure CLI: `az login`
- [ ] You're signed in to Visual Studio with the correct account
- [ ] Your account has the **Storage File Data Privileged Contributor** role on the storage account
- [ ] `AZURE_TENANT_ID` is set in `local.settings.json`
- [ ] Storage account name in `config/fileshare-config.json` is correct
- [ ] File share exists in the storage account
- [ ] You've waited 5-10 minutes after role assignment for propagation
- [ ] `CONFIG_LOCAL_PATH` points to an existing config file

---

## Debug Commands

### Test Authentication
```powershell
# Test Azure CLI authentication
az storage share list --account-name <account-name> --auth-mode login

# Test file share access
az storage file list --account-name <account-name> --share-name <share-name> --auth-mode login
```

### Test Snapshot Operations
```powershell
# Create a test snapshot manually
az storage share snapshot --account-name <account-name> --name <share-name> --auth-mode login

# List snapshots
az storage share list --account-name <account-name> --include-snapshots --query "[?name=='<share-name>']" --auth-mode login
```

### View Function Logs
When running locally with `func start`, watch for these log entries:
- `Configuring credential with explicit tenant ID` - Confirms tenant configuration
- `DefaultAzureCredential configured` - Shows auth chain order
- `Creating ShareClient for` - Shows attempted connections
- `Snapshot created successfully` - Confirms successful operations

---

## Common Pitfalls

1. **Using personal Microsoft account instead of Azure AD account**
   - File shares require Azure AD authentication, not Microsoft accounts
   - Sign in with your organizational account

2. **Multi-tenant scenarios**
   - If your account exists in multiple tenants, explicitly set `AZURE_TENANT_ID`
   - Use `az login --tenant <tenant-id>` to ensure correct tenant

3. **Role assignment delays**
   - Wait 5-10 minutes after assigning roles
   - Try `az account clear` and `az login` again to refresh tokens

4. **Storage account firewall**
   - If storage account has network restrictions, ensure your IP is allowed
   - Check "Allow Azure services on the trusted services list" is enabled

5. **Using connection strings instead of Managed Identity**
   - This solution uses OAuth/Managed Identity
   - Connection strings won't work with the current implementation

---

## Getting Help

If you continue to experience issues:

1. Enable diagnostic logging: Set `ENABLE_CREDENTIAL_DIAGNOSTICS=true`
2. Check the detailed logs in the console output
3. Verify all the items in the Local Development Checklist above
4. Test authentication using the Azure CLI commands above
5. Check Azure Service Health for any ongoing storage service issues

For more information:
- [Azure Files Authentication](https://learn.microsoft.com/azure/storage/files/storage-files-identity-auth-azure-active-directory-enable)
- [DefaultAzureCredential](https://learn.microsoft.com/dotnet/api/azure.identity.defaultazurecredential)
- [Azure RBAC for Storage](https://learn.microsoft.com/azure/storage/blobs/authorize-access-azure-active-directory)
