namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Configuration options for the file share client factory.
/// </summary>
public class FileShareClientOptions
{
    /// <summary>
    /// Optional client ID for user-assigned managed identity.
    /// If null, system-assigned managed identity or DefaultAzureCredential chain is used.
    /// </summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>
    /// Optional tenant ID to use for authentication.
    /// Recommended for local development to avoid multi-tenant issues.
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// Enable detailed credential diagnostic logging.
    /// Useful for troubleshooting authentication issues.
    /// </summary>
    public bool EnableCredentialDiagnostics { get; set; }
}
