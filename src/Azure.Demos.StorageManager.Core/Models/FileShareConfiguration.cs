namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Configuration for an individual file share.
/// </summary>
public class FileShareConfiguration
{
    /// <summary>
    /// Name of the Azure Storage Account.
    /// </summary>
    public required string StorageAccountName { get; set; }

    /// <summary>
    /// Name of the file share within the storage account.
    /// </summary>
    public required string FileShareName { get; set; }

    /// <summary>
    /// Whether this file share is enabled for snapshot management.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Retention policy for this file share.
    /// </summary>
    public RetentionPolicy RetentionPolicy { get; set; } = new();

    /// <summary>
    /// Custom metadata to add to snapshots.
    /// </summary>
    public Dictionary<string, string> SnapshotMetadata { get; set; } = [];

    /// <summary>
    /// Unique identifier for this file share configuration.
    /// </summary>
    public string Id => $"{StorageAccountName}/{FileShareName}";
}
