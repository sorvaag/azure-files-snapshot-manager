<#
.SYNOPSIS
    Deploys the Azure File Share Snapshot Manager Function App.

.DESCRIPTION
    This script deploys the Azure File Share Snapshot Manager Function App, configures
    managed identity permissions, uploads configuration files, and ensures file shares exist.

.PARAMETER ResourceGroup
    The Azure resource group containing the Function App and storage resources.

.PARAMETER FunctionAppName
    The name of the Function App. If not specified, will be auto-detected from deployment outputs.

.PARAMETER DeploymentName
    The name of the Bicep deployment to query for resource details. Default: "main"

.PARAMETER ProjectPath
    Relative path to the Function App .csproj file. Default: "src\Azure.Demos.StorageManager\Azure.Demos.StorageManager.csproj"

.PARAMETER Configuration
    Build configuration (Debug/Release). Default: "Release"

.PARAMETER ConfigFile
    Path to the configuration template file. Default: "src\config\fileshare-config.json"

.PARAMETER SkipConfigUpload
    Skip uploading the configuration file to blob storage.

.PARAMETER SkipDeploy
    Skip building and deploying the Function App code.

.PARAMETER SkipTests
    Skip post-deployment verification tests.

.PARAMETER EnsureRoleAssignments
    Automatically create required role assignments for the Function App managed identity. Default: $true

.PARAMETER ParametersFile
    Path to the Bicep parameters file. Default: "infra\parameters\dev.bicepparam"

.PARAMETER FileShareStorageAccountName
    Name of the storage account containing file shares to snapshot.

.PARAMETER GfsShareName
    Name of the file share using GFS retention policy.

.PARAMETER CountShareName
    Name of the file share using count-based retention policy.

.PARAMETER CountBasedMaxSnapshots
    Maximum number of snapshots for count-based retention. Default: 10

.EXAMPLE
    .\Deploy-FunctionApp.ps1 -ResourceGroup rg-snapshot-manager-dev

.EXAMPLE
    .\Deploy-FunctionApp.ps1 -ResourceGroup rg-snapshot-manager-prod -ParametersFile infra\parameters\prod.bicepparam -SkipTests
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, HelpMessage = "Azure resource group name")]
    [ValidateNotNullOrEmpty()]
    [string]$ResourceGroup,

    [Parameter(HelpMessage = "Function App name (auto-detected if not specified)")]
    [string]$FunctionAppName,

    [Parameter(HelpMessage = "Bicep deployment name")]
    [ValidateNotNullOrEmpty()]
    [string]$DeploymentName = "main",

    [Parameter(HelpMessage = "Path to Function App project file")]
    [ValidateNotNullOrEmpty()]
    [string]$ProjectPath = "src\Azure.Demos.StorageManager\Azure.Demos.StorageManager.csproj",

    [Parameter(HelpMessage = "Build configuration")]
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [Parameter(HelpMessage = "Path to configuration template file")]
    [string]$ConfigFile = "src\config\fileshare-config.json",

    [Parameter(HelpMessage = "Skip configuration upload")]
    [switch]$SkipConfigUpload,

    [Parameter(HelpMessage = "Skip Function App deployment")]
    [switch]$SkipDeploy,

    [Parameter(HelpMessage = "Skip post-deployment verification")]
    [switch]$SkipTests,

    [Parameter(HelpMessage = "Automatically create role assignments")]
    [bool]$EnsureRoleAssignments = $true,

    [Parameter(HelpMessage = "Path to Bicep parameters file")]
    [string]$ParametersFile = "infra\parameters\dev.bicepparam",

    [Parameter(HelpMessage = "Storage account name for file shares")]
    [string]$FileShareStorageAccountName = "stcfgsnapshotmgrdevqcmew",

    [Parameter(HelpMessage = "GFS file share name")]
    [string]$GfsShareName = "gfs-file-share",

    [Parameter(HelpMessage = "Count-based file share name")]
    [string]$CountShareName = "snap-count-file-share",

    [Parameter(HelpMessage = "Maximum snapshots for count-based retention")]
    [ValidateRange(1, 200)]
    [int]$CountBasedMaxSnapshots = 10
)

#region Initialization
$ErrorActionPreference = "Stop"
$WarningPreference = "Continue"
$VerbosePreference = if ($PSBoundParameters.ContainsKey('Verbose')) { 'Continue' } else { 'SilentlyContinue' }

# Required role definitions (using role IDs for consistency across tenants)
$RoleDefinitions = @{
    'StorageBlobDataReader'                = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'  # Read config from blob storage
    'StorageFileDataSMBShareContributor'   = '0c867c2a-1d8c-454a-a3db-ab2ea1bdc8bb'  # List/delete snapshots (data plane)
    'StorageAccountContributor'            = '17d1049b-9a84-46fb-8f53-869881c3d3ab'  # Create snapshots (control plane)
}

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Azure Snapshot Manager Deployment" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Resource Group: $ResourceGroup" -ForegroundColor White
Write-Host "Configuration: $Configuration" -ForegroundColor White
Write-Host ""
#endregion

#region Helper Functions
function Require-Command {
    <#
    .SYNOPSIS
        Validates that a required command is available.
    #>
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,
        
        [string]$InstallationHint
    )
    
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        $message = "Required command not found: $Name"
        if ($InstallationHint) {
            $message += ". $InstallationHint"
        }
        throw $message
    }
    
    Write-Verbose "✓ Command available: $Name"
}

function Get-ParamValueFromBicepParamFile {
    <#
    .SYNOPSIS
        Extracts a parameter value from a .bicepparam file.
    #>
    param(
        [Parameter(Mandatory = $true)]
        [string]$FilePath,
        
        [Parameter(Mandatory = $true)]
        [string]$ParamName
    )

    if (-not (Test-Path $FilePath)) {
        Write-Warning "Parameters file not found: $FilePath"
        return $null
    }

    $content = Get-Content -Path $FilePath -Raw
    
    # Try string pattern
    $pattern = "(?m)^\s*param\s+${ParamName}\s*=\s*'([^']*)'\s*$"
    $match = [regex]::Match($content, $pattern)
    if ($match.Success) {
        return $match.Groups[1].Value
    }

    # Try integer pattern
    $patternInt = "(?m)^\s*param\s+${ParamName}\s*=\s*(\d+)\s*$"
    $matchInt = [regex]::Match($content, $patternInt)
    if ($matchInt.Success) {
        return $matchInt.Groups[1].Value
    }

    return $null
}

function Ensure-RoleAssignment {
    <#
    .SYNOPSIS
        Creates a role assignment if it doesn't already exist.
    #>
    param(
        [Parameter(Mandatory = $true)]
        [string]$PrincipalId,
        
        [Parameter(Mandatory = $true)]
        [ValidateSet('User', 'ServicePrincipal', 'Group')]
        [string]$PrincipalType,
        
        [Parameter(Mandatory = $true)]
        [string]$RoleDefinitionId,
        
        [Parameter(Mandatory = $true)]
        [string]$Scope,
        
        [Parameter(Mandatory = $true)]
        [string]$RoleName
    )
    
    Write-Host "  Checking role assignment: $RoleName" -ForegroundColor Gray
    
    # Check if assignment already exists
    $existing = az role assignment list `
        --assignee $PrincipalId `
        --role $RoleDefinitionId `
        --scope $Scope `
        --query "[0].id" -o tsv 2>$null | Out-String
    
    $existing = $existing.Trim()
    
    if (-not [string]::IsNullOrWhiteSpace($existing)) {
        Write-Host "  ✓ Role assignment already exists" -ForegroundColor Green
        return $true
    }
    
    Write-Host "  → Creating role assignment..." -ForegroundColor Yellow
    
    try {
        az role assignment create `
            --assignee-object-id $PrincipalId `
            --assignee-principal-type $PrincipalType `
            --role $RoleDefinitionId `
            --scope $Scope `
            --output none
        
        Write-Host "  ✓ Role assignment created successfully" -ForegroundColor Green
        return $true
    }
    catch {
        Write-Warning "Failed to create role assignment for $RoleName : $_"
        return $false
    }
}

function Get-AzureResourceId {
    <#
    .SYNOPSIS
        Gets the full Azure resource ID for a storage account.
    #>
    param(
        [Parameter(Mandatory = $true)]
        [string]$ResourceGroup,
        
        [Parameter(Mandatory = $true)]
        [string]$StorageAccountName
    )
    
    $resourceId = az storage account show `
        --resource-group $ResourceGroup `
        --name $StorageAccountName `
        --query id -o tsv 2>$null | Out-String
    
    return $resourceId.Trim()
}
#endregion

#region Prerequisites Check
Write-Host "Validating prerequisites..." -ForegroundColor Cyan

Require-Command -Name "az" -InstallationHint "Install from https://aka.ms/azure-cli"
Require-Command -Name "dotnet" -InstallationHint "Install from https://dot.net"

# Verify Azure CLI is logged in
$accountInfo = az account show 2>$null
if (-not $accountInfo) {
    throw "Not logged in to Azure CLI. Run 'az login' first."
}

Write-Host "✓ Prerequisites validated" -ForegroundColor Green
Write-Host ""
#endregion

#region Path Resolution
Write-Host "Resolving file paths..." -ForegroundColor Cyan

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
Write-Verbose "Repository root: $repoRoot"

$projectPathResolved = Join-Path $repoRoot $ProjectPath
if (-not (Test-Path $projectPathResolved)) {
    throw "Project file not found: $projectPathResolved"
}
Write-Verbose "Project file: $projectPathResolved"

$configFileResolved = Join-Path $repoRoot $ConfigFile
if (-not (Test-Path $configFileResolved)) {
    Write-Warning "Config template not found: $configFileResolved (will be generated)"
}

$parametersFileResolved = if ([System.IO.Path]::IsPathRooted($ParametersFile)) {
    $ParametersFile
} else {
    Join-Path $repoRoot $ParametersFile
}

Write-Host "✓ Paths resolved" -ForegroundColor Green
Write-Host ""
#endregion

#region Parameter Resolution
Write-Host "Resolving deployment parameters..." -ForegroundColor Cyan

# Load parameters from Bicep parameter file if needed
if ((-not $FileShareStorageAccountName) -or (-not $GfsShareName) -or (-not $CountShareName)) {
    if (Test-Path $parametersFileResolved) {
        Write-Verbose "Reading parameters from: $parametersFileResolved"
        
        if (-not $FileShareStorageAccountName) {
            $FileShareStorageAccountName = Get-ParamValueFromBicepParamFile -FilePath $parametersFileResolved -ParamName "fileShareStorageAccountName"
        }
        if (-not $GfsShareName) {
            $GfsShareName = Get-ParamValueFromBicepParamFile -FilePath $parametersFileResolved -ParamName "gfsShareName"
        }
        if (-not $CountShareName) {
            $CountShareName = Get-ParamValueFromBicepParamFile -FilePath $parametersFileResolved -ParamName "countShareName"
        }
        $countMax = Get-ParamValueFromBicepParamFile -FilePath $parametersFileResolved -ParamName "countBasedMaxSnapshots"
        if ($countMax) {
            $CountBasedMaxSnapshots = [int]$countMax
        }
    }
}

# Auto-detect Function App name from deployment outputs
if (-not $FunctionAppName) {
    Write-Verbose "Detecting Function App name from deployment: $DeploymentName"
    
    $FunctionAppName = az deployment group show `
        --resource-group $ResourceGroup `
        --name $DeploymentName `
        --query "properties.outputs.functionAppName.value" -o tsv 2>$null | Out-String
    
    $FunctionAppName = $FunctionAppName.Trim()
}

# Fallback: query for first Function App in resource group
if (-not $FunctionAppName) {
    Write-Verbose "Querying for Function Apps in resource group"
    
    $FunctionAppName = az functionapp list `
        --resource-group $ResourceGroup `
        --query "[0].name" -o tsv 2>$null | Out-String
    
    $FunctionAppName = $FunctionAppName.Trim()
}

if (-not $FunctionAppName) {
    throw "Function App name could not be determined. Specify -FunctionAppName parameter."
}

# Get config storage account name from deployment
$configStorageAccount = az deployment group show `
    --resource-group $ResourceGroup `
    --name $DeploymentName `
    --query "properties.outputs.configStorageAccountName.value" -o tsv 2>$null | Out-String

$configStorageAccount = $configStorageAccount.Trim()

if (-not $FileShareStorageAccountName) {
    $FileShareStorageAccountName = $configStorageAccount
}
if (-not $configStorageAccount) {
    $configStorageAccount = $FileShareStorageAccountName
}

Write-Host "✓ Parameters resolved" -ForegroundColor Green
Write-Host "  Function App: $FunctionAppName" -ForegroundColor White
Write-Host "  Config Storage: $configStorageAccount" -ForegroundColor White
Write-Host "  File Share Storage: $FileShareStorageAccountName" -ForegroundColor White
Write-Host ""
#endregion

#region Managed Identity Configuration
Write-Host "Configuring managed identity..." -ForegroundColor Cyan

$identityJson = az functionapp identity show `
    --resource-group $ResourceGroup `
    --name $FunctionAppName -o json 2>$null | ConvertFrom-Json

if (-not $identityJson) {
    throw "Failed to retrieve managed identity information for Function App: $FunctionAppName"
}

$identityClientId = $null
$functionPrincipalId = $null

# Extract identity information
if ($identityJson.userAssignedIdentities) {
    $uamiEntry = $identityJson.userAssignedIdentities.PSObject.Properties | Select-Object -First 1
    if ($uamiEntry) {
        $identityClientId = [string]$uamiEntry.Value.clientId
        $functionPrincipalId = [string]$uamiEntry.Value.principalId
        Write-Verbose "User-Assigned Managed Identity detected"
    }
}
elseif ($identityJson.principalId) {
    $functionPrincipalId = [string]$identityJson.principalId
    Write-Verbose "System-Assigned Managed Identity detected"
}

$identityClientId = ($identityClientId | Out-String).Trim()
$functionPrincipalId = ($functionPrincipalId | Out-String).Trim()

if ([string]::IsNullOrWhiteSpace($functionPrincipalId)) {
    throw "No managed identity found on Function App. Ensure a managed identity is assigned."
}

Write-Host "✓ Managed identity retrieved" -ForegroundColor Green
Write-Host "  Principal ID: $functionPrincipalId" -ForegroundColor White
if ($identityClientId) {
    Write-Host "  Client ID: $identityClientId" -ForegroundColor White
}
Write-Host ""

# Configure app settings with managed identity client ID
if (-not [string]::IsNullOrWhiteSpace($identityClientId)) {
    Write-Host "Updating Function App configuration..." -ForegroundColor Cyan
    
    az functionapp config appsettings set `
        --resource-group $ResourceGroup `
        --name $FunctionAppName `
        --settings "MANAGED_IDENTITY_CLIENT_ID=$identityClientId" `
        --output none
    
    Write-Host "✓ App settings updated" -ForegroundColor Green
    Write-Host ""
}
#endregion

#region Function App Deployment
if (-not $SkipDeploy) {
    Write-Host "Building and deploying Function App..." -ForegroundColor Cyan
    
    $publishDir = Join-Path $env:TEMP ("snapshotmgr-publish-" + [System.Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $publishDir | Out-Null
    Write-Verbose "Publish directory: $publishDir"

    try {
        Write-Host "  → Publishing project ($Configuration)..." -ForegroundColor Gray
        dotnet publish $projectPathResolved -c $Configuration -o $publishDir --nologo
        
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish failed with exit code $LASTEXITCODE"
        }
        
        Write-Host "  ✓ Project published" -ForegroundColor Green

        $zipPath = Join-Path $env:TEMP "snapshotmgr-package.zip"
        if (Test-Path $zipPath) {
            Remove-Item $zipPath -Force
        }

        Write-Host "  → Creating deployment package..." -ForegroundColor Gray
        Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force
        
        $zipSizeMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
        Write-Host "  ✓ Package created ($zipSizeMB MB)" -ForegroundColor Green

        Write-Host "  → Deploying to Azure..." -ForegroundColor Gray
        az functionapp deployment source config-zip `
            --resource-group $ResourceGroup `
            --name $FunctionAppName `
            --src $zipPath `
            --output none
        
        if ($LASTEXITCODE -ne 0) {
            throw "Function App deployment failed with exit code $LASTEXITCODE"
        }
        
        Write-Host "✓ Function App deployed successfully" -ForegroundColor Green
        Write-Host ""
    }
    finally {
        # Cleanup temporary files
        if (Test-Path $publishDir) {
            Remove-Item $publishDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
else {
    Write-Host "⊘ Skipping Function App deployment" -ForegroundColor Yellow
    Write-Host ""
}
#endregion

#region RBAC Configuration
if ($EnsureRoleAssignments -and (-not [string]::IsNullOrWhiteSpace($functionPrincipalId))) {
    Write-Host "Configuring RBAC permissions..." -ForegroundColor Cyan
    
    # Get storage account resource IDs
    $fileShareStorageId = Get-AzureResourceId -ResourceGroup $ResourceGroup -StorageAccountName $FileShareStorageAccountName
    
    if ([string]::IsNullOrWhiteSpace($fileShareStorageId)) {
        Write-Warning "Could not retrieve resource ID for storage account: $FileShareStorageAccountName"
    }
    else {
        Write-Host "File Share Storage Account: $FileShareStorageAccountName" -ForegroundColor White
        
        # Role 1: Storage Blob Data Reader (for reading configuration)
        Ensure-RoleAssignment `
            -PrincipalId $functionPrincipalId `
            -PrincipalType ServicePrincipal `
            -RoleDefinitionId $RoleDefinitions['StorageBlobDataReader'] `
            -Scope $fileShareStorageId `
            -RoleName "Storage Blob Data Reader"
        
        # Role 2: Storage File Data SMB Share Contributor (for listing/deleting snapshots)
        Ensure-RoleAssignment `
            -PrincipalId $functionPrincipalId `
            -PrincipalType ServicePrincipal `
            -RoleDefinitionId $RoleDefinitions['StorageFileDataSMBShareContributor'] `
            -Scope $fileShareStorageId `
            -RoleName "Storage File Data SMB Share Contributor"
        
        # Role 3: Storage Account Contributor (for creating snapshots)
        Ensure-RoleAssignment `
            -PrincipalId $functionPrincipalId `
            -PrincipalType ServicePrincipal `
            -RoleDefinitionId $RoleDefinitions['StorageAccountContributor'] `
            -Scope $fileShareStorageId `
            -RoleName "Storage Account Contributor"
    }
    
    Write-Host "✓ RBAC configuration complete" -ForegroundColor Green
    Write-Host ""
    
    # Allow time for role assignments to propagate
    Write-Host "Waiting for role assignments to propagate..." -ForegroundColor Gray
    Start-Sleep -Seconds 15
}
else {
    Write-Host "⊘ Skipping RBAC configuration (EnsureRoleAssignments=$EnsureRoleAssignments)" -ForegroundColor Yellow
    Write-Host ""
}
#endregion

#region Configuration Upload
if (-not $SkipConfigUpload) {
    Write-Host "Preparing configuration upload..." -ForegroundColor Cyan
    
    if (-not $configStorageAccount) {
        throw "Config storage account name not resolved. Provide -FileShareStorageAccountName parameter."
    }

    $configPathToUpload = $configFileResolved

    # Generate dynamic configuration
    if ($FileShareStorageAccountName -and $GfsShareName -and $CountShareName) {
        Write-Host "  → Generating configuration file..." -ForegroundColor Gray
        
        $configObject = [ordered]@{
            version = "1.0"
            globalSettings = [ordered]@{
                maxSnapshotsThreshold = 190
                minRetainedSnapshots = 24
                emergencyCleanupThreshold = 195
                enableTelemetry = $true
                retryPolicy = [ordered]@{
                    maxRetries = 3
                    retryDelaySeconds = 5
                    retryStrategy = "exponential"
                }
            }
            fileShares = @(
                [ordered]@{
                    storageAccountName = $FileShareStorageAccountName
                    fileShareName = $GfsShareName
                    enabled = $true
                    retentionPolicy = [ordered]@{
                        type = "gfs"
                        hourly = [ordered]@{ enabled = $true; retainCount = 48 }
                        daily = [ordered]@{ enabled = $true; retainCount = 30; retainAtHour = 0 }
                        weekly = [ordered]@{ enabled = $true; retainCount = 12; retainOnDayOfWeek = "Sunday"; retainAtHour = 0 }
                        monthly = [ordered]@{ enabled = $true; retainCount = 12; retainOnDayOfMonth = 1; retainAtHour = 0 }
                    }
                    snapshotMetadata = [ordered]@{
                        department = "IT"
                        environment = "production"
                    }
                },
                [ordered]@{
                    storageAccountName = $FileShareStorageAccountName
                    fileShareName = $CountShareName
                    enabled = $true
                    retentionPolicy = [ordered]@{
                        type = "count-based"
                        maxSnapshots = $CountBasedMaxSnapshots
                    }
                    snapshotMetadata = [ordered]@{
                        department = "Engineering"
                        environment = "production"
                    }
                }
            )
        }

        $tempConfigPath = Join-Path $env:TEMP ("fileshare-config-" + [System.Guid]::NewGuid().ToString("N") + ".json")
        $configObject | ConvertTo-Json -Depth 10 | Set-Content -Path $tempConfigPath -Encoding UTF8
        $configPathToUpload = $tempConfigPath
        
        Write-Host "  ✓ Configuration generated" -ForegroundColor Green
    }

    # Ensure file shares exist
    if ($FileShareStorageAccountName -and $GfsShareName -and $CountShareName) {
        Write-Host "  → Ensuring file shares exist..." -ForegroundColor Gray
        
        az storage share-rm create `
            --resource-group $ResourceGroup `
            --storage-account $FileShareStorageAccountName `
            --name $GfsShareName `
            --output none 2>$null
        
        az storage share-rm create `
            --resource-group $ResourceGroup `
            --storage-account $FileShareStorageAccountName `
            --name $CountShareName `
            --output none 2>$null
        
        Write-Host "  ✓ File shares verified" -ForegroundColor Green
    }

    # Upload configuration to blob storage
    Write-Host "  → Uploading configuration to blob storage..." -ForegroundColor Gray
    
    try {
        az storage blob upload `
            --account-name $configStorageAccount `
            --container-name snapshot-config `
            --name fileshare-config.json `
            --file $configPathToUpload `
            --auth-mode login `
            --overwrite `
            --output none
        
        Write-Host "✓ Configuration uploaded successfully" -ForegroundColor Green
        Write-Host "  Location: $configStorageAccount/snapshot-config/fileshare-config.json" -ForegroundColor White
        Write-Host ""
    }
    catch {
        Write-Error "Failed to upload configuration: $_"
    }
    finally {
        # Cleanup temporary config file
        if ($tempConfigPath -and (Test-Path $tempConfigPath)) {
            Remove-Item $tempConfigPath -Force -ErrorAction SilentlyContinue
        }
    }
}
else {
    Write-Host "⊘ Skipping configuration upload" -ForegroundColor Yellow
    Write-Host ""
}
#endregion

#region Post-Deployment Verification
if (-not $SkipTests) {
    Write-Host "Running post-deployment verification..." -ForegroundColor Cyan
    
    # Check Function App state
    $appState = az functionapp show `
        --resource-group $ResourceGroup `
        --name $FunctionAppName `
        --query "state" -o tsv 2>$null
    
    Write-Host "  Function App State: $appState" -ForegroundColor $(if ($appState -eq "Running") { "Green" } else { "Yellow" })

    # List deployed functions
    Write-Host "  Deployed Functions:" -ForegroundColor White
    $functions = az functionapp function list `
        --resource-group $ResourceGroup `
        --name $FunctionAppName `
        --query "[].{Name:name, InvokeURL:invokeUrlTemplate}" -o json 2>$null | ConvertFrom-Json
    
    if ($functions) {
        foreach ($func in $functions) {
            Write-Host "    - $($func.Name)" -ForegroundColor Gray
        }
    }
    
    Write-Host ""
    Write-Host "✓ Post-deployment verification complete" -ForegroundColor Green
}
else {
    Write-Host "⊘ Skipping post-deployment verification" -ForegroundColor Yellow
}
#endregion

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Deployment Complete!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Function App: https://portal.azure.com/#@/resource$($fileShareStorageId -replace '/providers/Microsoft.Storage/storageAccounts/.*', '')/providers/Microsoft.Web/sites/$FunctionAppName" -ForegroundColor White
Write-Host ""

