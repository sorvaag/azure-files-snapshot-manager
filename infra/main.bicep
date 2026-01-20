// ============================================================================
// Azure File Share Snapshot Manager - Main Bicep Template
// ============================================================================
// This template deploys the infrastructure for the Azure File Share Snapshot
// Management solution including:
// - Azure Function App (Flex Consumption Plan)
// - Storage Account for Function App
// - Storage Account for configuration (optional)
// - Application Insights
// - Managed Identity and RBAC assignments
// ============================================================================

targetScope = 'resourceGroup'

// ============================================================================
// Parameters
// ============================================================================

@description('The name of the solution, used as base for resource naming')
@minLength(3)
@maxLength(20)
param solutionName string

@description('Location for all resources')
param location string = resourceGroup().location

@description('Environment name (dev, staging, prod)')
@allowed(['dev', 'staging', 'prod'])
param environment string = 'dev'

@description('List of storage accounts to grant snapshot management access to')
param targetStorageAccountResourceIds array = []

@description('Use user-assigned managed identity instead of system-assigned')
param useUserAssignedIdentity bool = false

@description('Enable Application Insights')
param enableApplicationInsights bool = true

@description('Log Analytics Workspace resource ID (optional, will create new if not provided)')
param logAnalyticsWorkspaceId string = ''

@description('Tags to apply to all resources')
param tags object = {}

@description('Maximum scale-out instance count for Flex Consumption')
@minValue(40)
@maxValue(1000)
param maximumInstanceCount int = 100

@description('Instance memory (MB) for Flex Consumption')
@allowed([2048, 4096])
param instanceMemoryMB int = 2048

@description('Function runtime for Flex Consumption')
@allowed(['dotnet-isolated'])
param functionAppRuntime string = 'dotnet-isolated'

@description('Function runtime version for Flex Consumption')
@allowed(['8.0'])
param functionAppRuntimeVersion string = '8.0'

// ============================================================================
// Variables
// ============================================================================

var baseName = toLower('${solutionName}-${environment}')
var functionAppName = 'func-${baseName}'
var storageAccountNameBase = replace('st${baseName}', '-', '')
var storageAccountNameSeed = uniqueString(resourceGroup().id, baseName)
var storageAccountName = toLower(take('${storageAccountNameBase}${storageAccountNameSeed}', 24))
var configStorageAccountNameBase = replace('stcfg${baseName}', '-', '')
var configStorageAccountNameSeed = uniqueString(resourceGroup().id, baseName, 'cfg')
var configStorageAccountName = toLower(take('${configStorageAccountNameBase}${configStorageAccountNameSeed}', 24))
var appInsightsName = 'appi-${baseName}'
var logAnalyticsName = 'log-${baseName}'
var userAssignedIdentityName = 'id-${baseName}'
var flexConsumptionPlanName = 'asp-${baseName}'
var functionDeploymentContainerName = toLower(take('deploy-${baseName}-${storageAccountNameSeed}', 63))

var defaultTags = {
  solution: solutionName
  environment: environment
  'managed-by': 'bicep'
}

var allTags = union(defaultTags, tags)

// Storage File Data SMB Share Contributor role (for data plane snapshot operations)
var storageFileDataContributorRoleId = '0c867c2a-1d8c-454a-a3db-ab2ea1bdc8bb'

// Storage Account Contributor role (for control plane snapshot creation)
var storageAccountContributorRoleId = '17d1049b-9a84-46fb-8f53-869881c3d3ab'

// Storage Blob Data Reader role (for configuration)
var storageBlobDataReaderRoleId = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'

// Storage Blob/Queue Data Contributor roles (for AzureWebJobsStorage with Managed Identity)
var storageBlobDataContributorRoleId = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
var storageQueueDataContributorRoleId = '974c5e8b-45b9-4653-ba55-5f855dd0fb88'

// ============================================================================
// User-Assigned Managed Identity (optional)
// ============================================================================

resource userAssignedIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = if (useUserAssignedIdentity) {
  name: userAssignedIdentityName
  location: location
  tags: allTags
}

// ============================================================================
// Log Analytics Workspace
// ============================================================================

resource logAnalyticsWorkspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = if (enableApplicationInsights && empty(logAnalyticsWorkspaceId)) {
  name: logAnalyticsName
  location: location
  tags: allTags
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
    features: {
      enableLogAccessUsingOnlyResourcePermissions: true
    }
  }
}

// ============================================================================
// Application Insights
// ============================================================================

resource applicationInsights 'Microsoft.Insights/components@2020-02-02' = if (enableApplicationInsights) {
  name: appInsightsName
  location: location
  tags: allTags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: empty(logAnalyticsWorkspaceId) ? logAnalyticsWorkspace.id : logAnalyticsWorkspaceId
    publicNetworkAccessForIngestion: 'Enabled'
    publicNetworkAccessForQuery: 'Enabled'
  }
}

// ============================================================================
// Storage Account for Function App
// ============================================================================

resource functionStorageAccount 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageAccountName
  location: location
  tags: allTags
  sku: {
    name: 'Standard_LRS'
  }
  kind: 'StorageV2'
  properties: {
    supportsHttpsTrafficOnly: true
    defaultToOAuthAuthentication: true
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    networkAcls: {
      defaultAction: 'Allow'
      bypass: 'AzureServices'
    }
  }
}

resource functionBlobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: functionStorageAccount
  name: 'default'
}

resource functionDeploymentContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: functionBlobService
  name: functionDeploymentContainerName
  properties: {
    publicAccess: 'None'
  }
}

// ============================================================================
// Storage Account for Configuration
// ============================================================================

resource configStorageAccount 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: configStorageAccountName
  location: location
  tags: allTags
  sku: {
    name: 'Standard_LRS'
  }
  kind: 'StorageV2'
  properties: {
    supportsHttpsTrafficOnly: true
    defaultToOAuthAuthentication: true
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    networkAcls: {
      defaultAction: 'Allow'
      bypass: 'AzureServices'
    }
  }
}

resource configBlobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: configStorageAccount
  name: 'default'
}

resource configContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: configBlobService
  name: 'snapshot-config'
  properties: {
    publicAccess: 'None'
  }
}

// File service and file shares for snapshot management
resource configFileService 'Microsoft.Storage/storageAccounts/fileServices@2023-05-01' = {
  parent: configStorageAccount
  name: 'default'
  properties: {
    shareDeleteRetentionPolicy: {
      enabled: true
      days: 7
    }
  }
}

resource gfsFileShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2023-05-01' = {
  parent: configFileService
  name: 'gfs-based-snaps'
  properties: {
    enabledProtocols: 'SMB'
    shareQuota: 100
  }
}

resource countFileShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2023-05-01' = {
  parent: configFileService
  name: 'count-based-snaps'
  properties: {
    enabledProtocols: 'SMB'
    shareQuota: 100
  }
}

// ============================================================================
// Azure Functions Flex Consumption Plan
// ============================================================================

resource flexConsumptionPlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: flexConsumptionPlanName
  location: location
  tags: allTags
  kind: 'functionapp'
  sku: {
    tier: 'FlexConsumption'
    name: 'FC1'
  }
  properties: {
    reserved: true // Required for Linux
  }
}

// ============================================================================
// Azure Function App
// ============================================================================

resource functionApp 'Microsoft.Web/sites@2023-12-01' = {
  name: functionAppName
  location: location
  tags: allTags
  kind: 'functionapp,linux'
  identity: useUserAssignedIdentity ? {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${userAssignedIdentity.id}': {}
    }
  } : {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: flexConsumptionPlan.id
    reserved: true
    httpsOnly: true
    publicNetworkAccess: 'Enabled'
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: '${functionStorageAccount.properties.primaryEndpoints.blob}${functionDeploymentContainerName}'
          authentication: useUserAssignedIdentity ? {
            type: 'UserAssignedIdentity'
            userAssignedIdentityResourceId: userAssignedIdentity.id
          } : {
            type: 'SystemAssignedIdentity'
          }
        }
      }
      scaleAndConcurrency: {
        maximumInstanceCount: maximumInstanceCount
        instanceMemoryMB: instanceMemoryMB
      }
      runtime: {
        name: functionAppRuntime
        version: functionAppRuntimeVersion
      }
    }
    siteConfig: {
      minTlsVersion: '1.2'
      appSettings: [
        {
          name: 'AzureWebJobsStorage__accountName'
          value: functionStorageAccount.name
        }
        {
          name: 'AzureWebJobsStorage__credential'
          value: 'ManagedIdentity'
        }
        {
          name: 'AzureWebJobsStorage__clientId'
          value: useUserAssignedIdentity ? (userAssignedIdentity.?properties.clientId ?? '') : ''
        }
        {
          name: 'AzureWebJobsStorage__blobServiceUri'
          value: functionStorageAccount.properties.primaryEndpoints.blob
        }
        {
          name: 'AzureWebJobsStorage__queueServiceUri'
          value: functionStorageAccount.properties.primaryEndpoints.queue
        }
        {
          name: 'AzureWebJobsStorage__tableServiceUri'
          value: functionStorageAccount.properties.primaryEndpoints.table
        }
        {
          name: 'FUNCTIONS_EXTENSION_VERSION'
          value: '~4'
        }
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: enableApplicationInsights ? (applicationInsights.?properties.ConnectionString ?? '') : ''
        }
        {
          name: 'SnapshotCreationSchedule'
          value: '0 0 * * * *'
        }
        {
          name: 'SnapshotCleanupSchedule'
          value: '0 0 2 * * *'
        }
        {
          name: 'CONFIG_STORAGE_ACCOUNT'
          value: configStorageAccount.name
        }
        {
          name: 'CONFIG_CONTAINER_NAME'
          value: 'snapshot-config'
        }
        {
          name: 'CONFIG_BLOB_NAME'
          value: 'fileshare-config.json'
        }
        {
          name: 'MANAGED_IDENTITY_CLIENT_ID'
          value: useUserAssignedIdentity ? (userAssignedIdentity.?properties.clientId ?? '') : ''
        }
        {
          name: 'MAX_SNAPSHOTS_THRESHOLD'
          value: '190'
        }
        {
          name: 'MIN_RETAINED_SNAPSHOTS'
          value: '24'
        }
      ]
      cors: {
        allowedOrigins: ['https://portal.azure.com']
      }
    }
  }
}

// ============================================================================
// RBAC Assignments
// ============================================================================

// Get the principal ID based on identity type
var functionAppPrincipalId = useUserAssignedIdentity ? (userAssignedIdentity.?properties.principalId ?? '') : functionApp.identity.principalId

// Grant access to config storage account (Blob Data Reader)
resource configStorageRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(configStorageAccount.id, functionAppName, storageBlobDataReaderRoleId)
  scope: configStorageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataReaderRoleId)
    principalId: functionAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

// Grant access to config storage account file shares (SMB Share Contributor)
resource configStorageFileShareRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(configStorageAccount.id, functionAppName, storageFileDataContributorRoleId)
  scope: configStorageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageFileDataContributorRoleId)
    principalId: functionAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

// Grant Storage Account Contributor for snapshot creation (control plane)
resource configStorageAccountContributorRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(configStorageAccount.id, functionAppName, storageAccountContributorRoleId)
  scope: configStorageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageAccountContributorRoleId)
    principalId: functionAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

// Grant access to function storage account (for AzureWebJobsStorage)
resource functionStorageBlobRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(functionStorageAccount.id, functionAppName, storageBlobDataContributorRoleId)
  scope: functionStorageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributorRoleId)
    principalId: functionAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

resource functionStorageQueueRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(functionStorageAccount.id, functionAppName, storageQueueDataContributorRoleId)
  scope: functionStorageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageQueueDataContributorRoleId)
    principalId: functionAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

// ============================================================================
// Target Storage Account RBAC Assignments (for file share snapshot access)
// ============================================================================

var targetStorageAccounts = [for storageAccountId in targetStorageAccountResourceIds: {
  id: storageAccountId
  name: last(split(storageAccountId, '/'))
  resourceGroupName: split(storageAccountId, '/')[4]
}]

// Assign SMB Share Contributor role to target storage accounts (for data plane operations)
module targetStorageFileShareRoleAssignments 'modules/storage-role-assignment.bicep' = [for target in targetStorageAccounts: {
  scope: resourceGroup(target.resourceGroupName)
  params: {
    storageAccountName: target.name
    principalId: functionAppPrincipalId
    roleDefinitionId: storageFileDataContributorRoleId
    roleAssignmentNameSeed: '${functionAppName}-smb'
  }
}]

// Assign Storage Account Contributor role to target storage accounts (for control plane snapshot creation)
module targetStorageAccountContributorRoleAssignments 'modules/storage-role-assignment.bicep' = [for target in targetStorageAccounts: {
  scope: resourceGroup(target.resourceGroupName)
  params: {
    storageAccountName: target.name
    principalId: functionAppPrincipalId
    roleDefinitionId: storageAccountContributorRoleId
    roleAssignmentNameSeed: '${functionAppName}-contributor'
  }
}]

// ============================================================================
// Outputs
// ============================================================================

@description('The name of the deployed Function App')
output functionAppName string = functionApp.name

@description('The resource ID of the Function App')
output functionAppResourceId string = functionApp.id

@description('The default hostname of the Function App')
output functionAppHostName string = functionApp.properties.defaultHostName

@description('The principal ID of the Function App managed identity')
output functionAppPrincipalId string = functionAppPrincipalId

@description('The client ID of the managed identity (for user-assigned)')
output managedIdentityClientId string = useUserAssignedIdentity ? (userAssignedIdentity.?properties.clientId ?? '') : ''

@description('The name of the configuration storage account')
output configStorageAccountName string = configStorageAccount.name

@description('Application Insights connection string')
output appInsightsConnectionString string = enableApplicationInsights ? (applicationInsights.?properties.ConnectionString ?? '') : ''

@description('Application Insights instrumentation key')
output appInsightsInstrumentationKey string = enableApplicationInsights ? (applicationInsights.?properties.InstrumentationKey ?? '') : ''
