# Azure File Share Snapshot Manager - Local Development Setup Script
# This script helps configure your local environment for debugging

Write-Host "=== Azure File Share Snapshot Manager - Setup ===" -ForegroundColor Cyan
Write-Host ""

# Step 1: Verify Azure CLI is installed
Write-Host "[1/6] Checking Azure CLI installation..." -ForegroundColor Yellow
try {
    $azVersion = az version --query '"azure-cli"' -o tsv
    Write-Host "  ✓ Azure CLI version $azVersion installed" -ForegroundColor Green
} catch {
    Write-Host "  ✗ Azure CLI not found. Please install from: https://aka.ms/installazurecliwindows" -ForegroundColor Red
    exit 1
}

# Step 2: Sign in to Azure
Write-Host ""
Write-Host "[2/6] Azure Authentication..." -ForegroundColor Yellow
$currentUser = az account show --query user.name -o tsv 2>$null
if ($LASTEXITCODE -ne 0) {
    Write-Host "  Please sign in to Azure..." -ForegroundColor Cyan
    az login
} else {
    Write-Host "  ✓ Already signed in as: $currentUser" -ForegroundColor Green
    $continue = Read-Host "  Use this account? (Y/n)"
    if ($continue -eq 'n' -or $continue -eq 'N') {
        az login
    }
}

# Get tenant and subscription information
$tenantId = az account show --query tenantId -o tsv
$subscriptionId = az account show --query id -o tsv
$subscriptionName = az account show --query name -o tsv

Write-Host ""
Write-Host "  Current Azure Context:" -ForegroundColor Cyan
Write-Host "  - Tenant ID: $tenantId" -ForegroundColor White
Write-Host "  - Subscription: $subscriptionName" -ForegroundColor White
Write-Host "  - Subscription ID: $subscriptionId" -ForegroundColor White

# Step 3: Get storage account information
Write-Host ""
Write-Host "[3/6] Storage Account Configuration..." -ForegroundColor Yellow
$storageAccountName = Read-Host "  Enter your storage account name"

# Verify storage account exists
Write-Host "  Verifying storage account..." -ForegroundColor Cyan
$storageAccount = az storage account show --name $storageAccountName 2>$null
if ($LASTEXITCODE -ne 0) {
    Write-Host "  ✗ Storage account '$storageAccountName' not found or you don't have access" -ForegroundColor Red
    Write-Host ""
    Write-Host "  Available storage accounts in subscription:" -ForegroundColor Cyan
    az storage account list --query "[].{Name:name, ResourceGroup:resourceGroup, Location:location}" -o table
    exit 1
}

$resourceGroupName = az storage account show --name $storageAccountName --query resourceGroup -o tsv
Write-Host "  ✓ Storage account found in resource group: $resourceGroupName" -ForegroundColor Green

# Step 4: Get or create file share
Write-Host ""
Write-Host "[4/6] File Share Configuration..." -ForegroundColor Yellow
Write-Host "  Available file shares in '$storageAccountName':" -ForegroundColor Cyan
az storage share list --account-name $storageAccountName --query "[].name" -o table 2>$null

$fileShareName = Read-Host "  Enter file share name (or press Enter to create a test share)"
if ([string]::IsNullOrWhiteSpace($fileShareName)) {
    $fileShareName = "snapshot-test-share"
    Write-Host "  Creating test file share: $fileShareName" -ForegroundColor Cyan
    az storage share create --account-name $storageAccountName --name $fileShareName --auth-mode login
    Write-Host "  ✓ File share created" -ForegroundColor Green
} else {
    # Verify file share exists
    $shareExists = az storage share exists --account-name $storageAccountName --name $fileShareName --auth-mode login --query exists -o tsv 2>$null
    if ($shareExists -eq "true") {
        Write-Host "  ✓ File share exists" -ForegroundColor Green
    } else {
        Write-Host "  File share not found. Creating..." -ForegroundColor Cyan
        az storage share create --account-name $storageAccountName --name $fileShareName --auth-mode login
        Write-Host "  ✓ File share created" -ForegroundColor Green
    }
}

# Step 5: Assign RBAC role
Write-Host ""
Write-Host "[5/6] Configuring RBAC Permissions..." -ForegroundColor Yellow
$userObjectId = az ad signed-in-user show --query id -o tsv
$storageAccountId = "/subscriptions/$subscriptionId/resourceGroups/$resourceGroupName/providers/Microsoft.Storage/storageAccounts/$storageAccountName"

Write-Host "  Checking current role assignments..." -ForegroundColor Cyan
$hasRole = az role assignment list --assignee $userObjectId --scope $storageAccountId --query "[?roleDefinitionName=='Storage File Data Privileged Contributor'].roleDefinitionName" -o tsv

if ([string]::IsNullOrWhiteSpace($hasRole)) {
    Write-Host "  Assigning 'Storage File Data Privileged Contributor' role..." -ForegroundColor Cyan
    az role assignment create `
        --role "Storage File Data Privileged Contributor" `
        --assignee $userObjectId `
        --scope $storageAccountId
    
    Write-Host "  ✓ Role assigned successfully" -ForegroundColor Green
    Write-Host "  ⚠ Note: Role propagation can take 5-10 minutes" -ForegroundColor Yellow
} else {
    Write-Host "  ✓ Role already assigned" -ForegroundColor Green
}

# Step 6: Update configuration files
Write-Host ""
Write-Host "[6/6] Updating Configuration Files..." -ForegroundColor Yellow

# Update local.settings.json
$localSettingsPath = "Azure.Demos.StorageManager\local.settings.json"
if (Test-Path $localSettingsPath) {
    $settings = Get-Content $localSettingsPath | ConvertFrom-Json
    $settings.Values.AZURE_TENANT_ID = $tenantId
    $settings.Values.ENABLE_CREDENTIAL_DIAGNOSTICS = "true"
    $settings | ConvertTo-Json -Depth 10 | Set-Content $localSettingsPath
    Write-Host "  ✓ Updated local.settings.json with AZURE_TENANT_ID" -ForegroundColor Green
} else {
    Write-Host "  ⚠ local.settings.json not found at: $localSettingsPath" -ForegroundColor Yellow
}

# Update config file
$configPath = "Azure.Demos.StorageManager\config\fileshare-config.json"
if (Test-Path $configPath) {
    $config = Get-Content $configPath | ConvertFrom-Json
    
    # Update first file share configuration
    if ($config.fileShares.Count -gt 0) {
        $config.fileShares[0].storageAccountName = $storageAccountName
        $config.fileShares[0].fileShareName = $fileShareName
        $config.fileShares[0].enabled = $true
        
        # Disable other shares
        for ($i = 1; $i -lt $config.fileShares.Count; $i++) {
            $config.fileShares[$i].enabled = $false
        }
    }
    
    $config | ConvertTo-Json -Depth 10 | Set-Content $configPath
    Write-Host "  ✓ Updated fileshare-config.json with your storage account details" -ForegroundColor Green
} else {
    Write-Host "  ⚠ fileshare-config.json not found at: $configPath" -ForegroundColor Yellow
}

# Summary
Write-Host ""
Write-Host "=== Setup Complete ===" -ForegroundColor Green
Write-Host ""
Write-Host "Configuration Summary:" -ForegroundColor Cyan
Write-Host "  • Tenant ID: $tenantId" -ForegroundColor White
Write-Host "  • Subscription: $subscriptionName" -ForegroundColor White
Write-Host "  • Storage Account: $storageAccountName" -ForegroundColor White
Write-Host "  • File Share: $fileShareName" -ForegroundColor White
Write-Host "  • RBAC Role: Storage File Data Privileged Contributor" -ForegroundColor White
Write-Host ""
Write-Host "Next Steps:" -ForegroundColor Cyan
Write-Host "  1. Wait 5-10 minutes for role assignment to propagate" -ForegroundColor White
Write-Host "  2. Open the solution in Visual Studio" -ForegroundColor White
Write-Host "  3. Press F5 to start debugging" -ForegroundColor White
Write-Host "  4. Check console output for authentication messages" -ForegroundColor White
Write-Host ""
Write-Host "Troubleshooting:" -ForegroundColor Cyan
Write-Host "  • If authentication fails, see TROUBLESHOOTING.md" -ForegroundColor White
Write-Host "  • Enable diagnostics in local.settings.json (ENABLE_CREDENTIAL_DIAGNOSTICS=true)" -ForegroundColor White
Write-Host "  • Verify you're signed in: az account show" -ForegroundColor White
Write-Host ""
Write-Host "Happy debugging! 🚀" -ForegroundColor Green
