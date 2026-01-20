using Azure.Demos.StorageManager.Core.Extensions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

// Add Application Insights telemetry
builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

// Add snapshot management services
builder.Services.AddSnapshotManagement(
    clientOptions =>
    {
        // Configure managed identity client ID if specified
        clientOptions.ManagedIdentityClientId = builder.Configuration["MANAGED_IDENTITY_CLIENT_ID"];

        // Configure tenant ID for local development (recommended)
        clientOptions.TenantId = builder.Configuration["AZURE_TENANT_ID"];

        // Enable credential diagnostics for troubleshooting
        clientOptions.EnableCredentialDiagnostics =
            bool.TryParse(builder.Configuration["ENABLE_CREDENTIAL_DIAGNOSTICS"], out var enableDiag) && enableDiag;
    },
    providerOptions =>
    {
        // Configure where to load configuration from
        providerOptions.StorageAccountName = builder.Configuration["CONFIG_STORAGE_ACCOUNT"];
        providerOptions.ContainerName = builder.Configuration["CONFIG_CONTAINER_NAME"] ?? "snapshot-config";
        providerOptions.BlobName = builder.Configuration["CONFIG_BLOB_NAME"] ?? "fileshare-config.json";
        providerOptions.ManagedIdentityClientId = builder.Configuration["MANAGED_IDENTITY_CLIENT_ID"];
        providerOptions.LocalConfigPath = builder.Configuration["CONFIG_LOCAL_PATH"];
    });

builder.Build().Run();

