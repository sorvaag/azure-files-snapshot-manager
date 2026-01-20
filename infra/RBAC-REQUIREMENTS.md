# RBAC Requirements for Azure File Share Snapshot Manager

## Overview

The Azure File Share Snapshot Manager requires specific Azure RBAC roles to perform snapshot management operations using managed identity authentication (without storage account keys).

## Required Roles for Function App Managed Identity

The following roles must be assigned to the Function App's **User-Assigned Managed Identity** (UAMI) on the storage account:

### 1. Storage Blob Data Reader
- **Role ID**: `2a2b9908-6ea1-4ae2-8e65-a410df84e7d1`
- **Purpose**: Read configuration files from blob storage
- **Scope**: Storage account containing configuration blob
- **Operations**:
  - Read `snapshot-config/fileshare-config.json` from blob storage
  - OAuth authentication for blob access

### 2. Storage File Data Privileged Contributor
- **Role ID**: `69566ab7-960f-475b-8e7c-b3118f30c6bd`
- **Purpose**: Data plane operations on file shares and snapshots
- **Scope**: Storage account containing file shares to snapshot
- **Operations**:
  - List file share snapshots (`GetSharesAsync` with `ShareStates.Snapshots`)
  - Delete file share snapshots (`DeleteAsync`)
  - Read/write files with backup semantics
  - Modify file permissions

### 3. Storage Account Contributor
- **Role ID**: `17d1049b-9a84-46fb-8f53-869881c3d3ab`
- **Purpose**: Management plane operations for snapshot creation
- **Scope**: Storage account containing file shares to snapshot
- **Operations**:
  - Create file share snapshots (`CreateSnapshotAsync`)
  - Manage share-level resources

## Removed/Not Required Roles

### Storage File Data SMB Share Contributor (Removed)
- **Role ID**: `0c867c2a-1d8c-454a-a3db-ab2ea1bdc8bb`
- **Why Removed**: Redundant - permissions are fully covered by Storage File Data Privileged Contributor
- **Previous Purpose**: Basic file CRUD operations (read/write/delete)

## Architecture Notes

### Control Plane vs Data Plane

**Control Plane (Management Plane)**:
- Managed via Azure Resource Manager (ARM) API
- Creates/modifies Azure resources
- Example: `FileShare` resource creation/deletion
- **Snapshot creation** (`CreateSnapshotAsync`) is a **control plane operation**

**Data Plane**:
- Managed via Azure Storage REST API (FileREST API)
- Accesses file share data and metadata
- Example: File CRUD, directory operations
- **Snapshot listing and deletion** are **data plane operations**

### Why Three Roles?

1. **Storage Blob Data Reader**: Needed for configuration loading (separate concern)
2. **Storage File Data Privileged Contributor**: Data plane access for snapshots (list/delete)
3. **Storage Account Contributor**: Control plane access for snapshot creation

This separation follows Azure's principle of least privilege while enabling full snapshot management functionality.

## OAuth Support for Snapshots

As confirmed by successful testing, Azure Files **does support OAuth/managed identity authentication** for snapshot operations when:

1. Appropriate RBAC roles are assigned (as listed above)
2. `ShareTokenIntent.Backup` is configured in the SDK
3. Storage account has `defaultToOAuthAuthentication: true`
4. Storage account key access can be disabled (`allowSharedKeyAccess: false`)

**No shared keys are required** for this implementation.

## Deployment

The deployment script (`Deploy-FunctionApp.ps1`) automatically assigns these roles when run with `-EnsureRoleAssignments $true` (default).

### Manual Role Assignment

```powershell
$principalId = "d36164e7-5d0f-4801-b3b4-de78a3e48010"  # UAMI principal ID
$storageAccountId = "/subscriptions/.../storageAccounts/stcfgsnapshotmgrdevqcmew"

# Storage Blob Data Reader
az role assignment create `
    --assignee-object-id $principalId `
    --assignee-principal-type ServicePrincipal `
    --role "2a2b9908-6ea1-4ae2-8e65-a410df84e7d1" `
    --scope $storageAccountId

# Storage File Data Privileged Contributor
az role assignment create `
    --assignee-object-id $principalId `
    --assignee-principal-type ServicePrincipal `
    --role "69566ab7-960f-475b-8e7c-b3118f30c6bd" `
    --scope $storageAccountId

# Storage Account Contributor
az role assignment create `
    --assignee-object-id $principalId `
    --assignee-principal-type ServicePrincipal `
    --role "17d1049b-9a84-46fb-8f53-869881c3d3ab" `
    --scope $storageAccountId
```

## Verification

To verify role assignments:

```powershell
az role assignment list `
    --assignee <principal-id> `
    --scope <storage-account-resource-id> `
    --output table
```

Expected output should show exactly three roles as documented above.

## References

- [Azure Files OAuth Documentation](https://learn.microsoft.com/azure/storage/files/authorize-oauth-rest)
- [Azure Storage Data Plane RBAC Roles](https://learn.microsoft.com/azure/role-based-access-control/built-in-roles#storage)
- [ShareTokenIntent Enumeration](https://learn.microsoft.com/dotnet/api/azure.storage.files.shares.models.sharetokenintent)
