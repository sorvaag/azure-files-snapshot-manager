// ============================================================================
// Storage Role Assignment Module
// ============================================================================
// This module assigns an RBAC role to a storage account for the specified
// principal (managed identity).
// ============================================================================

targetScope = 'resourceGroup'

@description('The name of the target storage account')
param storageAccountName string

@description('The principal ID to grant access to')
param principalId string

@description('The role definition ID to assign')
param roleDefinitionId string

@description('Stable seed to ensure role assignment name determinism')
param roleAssignmentNameSeed string

// Reference existing storage account
resource storageAccount 'Microsoft.Storage/storageAccounts@2023-05-01' existing = {
  name: storageAccountName
}

// Create role assignment
resource roleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storageAccount.id, roleDefinitionId, roleAssignmentNameSeed)
  scope: storageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roleDefinitionId)
    principalId: principalId
    principalType: 'ServicePrincipal'
  }
}

output roleAssignmentId string = roleAssignment.id
