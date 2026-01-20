namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Configuration options for the configuration provider.
/// </summary>
public class ConfigurationProviderOptions
{
    /// <summary>
    /// Storage account name where configuration is stored.
    /// </summary>
    public string? StorageAccountName { get; set; }

    /// <summary>
    /// Container name for configuration blob.
    /// </summary>
    public string ContainerName { get; set; } = "snapshot-config";

    /// <summary>
    /// Blob name for configuration file.
    /// </summary>
    public string BlobName { get; set; } = "fileshare-config.json";

    /// <summary>
    /// Optional managed identity client ID.
    /// </summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>
    /// Local file path for configuration (for local development).
    /// </summary>
    public string? LocalConfigPath { get; set; }
}
