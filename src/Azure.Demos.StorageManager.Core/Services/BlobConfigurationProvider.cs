using Azure.Demos.StorageManager.Core.Models;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Loads configuration from Azure Blob Storage or local file.
/// </summary>
public class BlobConfigurationProvider : ISnapshotConfigurationProvider
{
    private readonly ConfigurationProviderOptions _options;
    private readonly ILogger<BlobConfigurationProvider> _logger;
    private readonly JsonSerializerOptions _jsonOptions;

    public BlobConfigurationProvider(
        IOptions<ConfigurationProviderOptions> options,
        ILogger<BlobConfigurationProvider> logger)
    {
        _options = options.Value;
        _logger = logger;
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
        };
    }

    /// <inheritdoc />
    public async Task<SnapshotConfiguration> LoadConfigurationAsync(CancellationToken cancellationToken = default)
    {
        // Try local file first (for development)
        if (!string.IsNullOrEmpty(_options.LocalConfigPath) && File.Exists(_options.LocalConfigPath))
        {
            _logger.LogInformation("Loading configuration from local file: {Path}", _options.LocalConfigPath);
            return await LoadFromLocalFileAsync(_options.LocalConfigPath, cancellationToken);
        }

        // Load from Azure Blob Storage
        if (string.IsNullOrEmpty(_options.StorageAccountName))
        {
            _logger.LogWarning("No storage account configured. Using default configuration.");
            return GetDefaultConfiguration();
        }

        _logger.LogInformation(
            "Loading configuration from blob storage: {StorageAccount}/{Container}/{Blob}",
            _options.StorageAccountName,
            _options.ContainerName,
            _options.BlobName);

        return await LoadFromBlobStorageAsync(cancellationToken);
    }

    private async Task<SnapshotConfiguration> LoadFromLocalFileAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var json = await File.ReadAllTextAsync(path, cancellationToken);
            var config = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

            return config ?? GetDefaultConfiguration();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load configuration from local file: {Path}", path);
            return GetDefaultConfiguration();
        }
    }

    private async Task<SnapshotConfiguration> LoadFromBlobStorageAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrEmpty(_options.ManagedIdentityClientId))
            {
                _logger.LogInformation(
                    "Using DefaultAzureCredential (system-assigned managed identity or dev credentials) for configuration access.");
            }
            else
            {
                _logger.LogInformation(
                    "Using user-assigned managed identity for configuration access: {ClientId}",
                    MaskClientId(_options.ManagedIdentityClientId));
            }

            var credential = string.IsNullOrEmpty(_options.ManagedIdentityClientId)
                ? new DefaultAzureCredential()
                : new DefaultAzureCredential(new DefaultAzureCredentialOptions
                {
                    ManagedIdentityClientId = _options.ManagedIdentityClientId
                });

            var blobUri = new Uri(
                $"https://{_options.StorageAccountName}.blob.core.windows.net/{_options.ContainerName}/{_options.BlobName}");

            var blobClient = new BlobClient(blobUri, credential);

            var response = await blobClient.DownloadContentAsync(cancellationToken);
            var json = response.Value.Content.ToString();

            var config = JsonSerializer.Deserialize<SnapshotConfiguration>(json, _jsonOptions);

            _logger.LogInformation(
                "Configuration loaded successfully. Version: {Version}, FileShares: {Count}",
                config?.Version,
                config?.FileShares.Count);

            return config ?? GetDefaultConfiguration();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to load configuration from blob storage: {StorageAccount}/{Container}/{Blob}",
                _options.StorageAccountName,
                _options.ContainerName,
                _options.BlobName);

            return GetDefaultConfiguration();
        }
    }

    private static string MaskClientId(string clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return "(none)";
        }

        var suffix = clientId.Length <= 6 ? clientId : clientId[^6..];
        return $"***{suffix}";
    }

    private static SnapshotConfiguration GetDefaultConfiguration()
    {
        return new SnapshotConfiguration
        {
            Version = "1.0",
            GlobalSettings = new GlobalSettings(),
            FileShares = []
        };
    }
}
