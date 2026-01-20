using Azure.Core;
using Azure.Identity;
using Azure.Storage.Files.Shares;
using Azure.Storage.Files.Shares.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Factory for creating authenticated Azure File Share clients using Managed Identity.
/// </summary>
public class FileShareClientFactory : IFileShareClientFactory
{
    private readonly TokenCredential _credential;
    private readonly ILogger<FileShareClientFactory> _logger;
    private readonly ShareClientOptions _shareClientOptions;

    public FileShareClientFactory(
        IOptions<FileShareClientOptions> options,
        ILogger<FileShareClientFactory> logger)
    {
        _logger = logger;

        var clientId = options.Value.ManagedIdentityClientId;

        // Use DefaultAzureCredential which supports:
        // - Visual Studio credential (for local dev)
        // - Azure CLI credential (for local dev)
        // - Managed Identity (for Azure hosting)
        // - Environment variables
        if (!string.IsNullOrEmpty(clientId))
        {
            _logger.LogInformation(
                "Configuring credential with user-assigned managed identity: {ClientId}",
                clientId);

            _credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
            {
                ManagedIdentityClientId = clientId
            });
        }
        else
        {
            _logger.LogInformation(
                "Configuring credential with DefaultAzureCredential (system-assigned MI or dev credentials)");

            _credential = new DefaultAzureCredential();
        }

        // Configure ShareClientOptions for OAuth authentication
        _shareClientOptions = new ShareClientOptions
        {
            // Required for OAuth authentication with Azure Files
            ShareTokenIntent = ShareTokenIntent.Backup
        };
    }

    /// <inheritdoc />
    public ShareClient CreateShareClient(string storageAccountName, string fileShareName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageAccountName);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileShareName);

        var shareUri = new Uri($"https://{storageAccountName}.file.core.windows.net/{fileShareName}");

        _logger.LogDebug(
            "Creating ShareClient for {StorageAccount}/{FileShare}",
            storageAccountName,
            fileShareName);

        return new ShareClient(shareUri, _credential, _shareClientOptions);
    }

    /// <inheritdoc />
    public ShareServiceClient CreateShareServiceClient(string storageAccountName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageAccountName);

        var serviceUri = new Uri($"https://{storageAccountName}.file.core.windows.net");

        _logger.LogDebug(
            "Creating ShareServiceClient for {StorageAccount}",
            storageAccountName);

        return new ShareServiceClient(serviceUri, _credential, _shareClientOptions);
    }
}
