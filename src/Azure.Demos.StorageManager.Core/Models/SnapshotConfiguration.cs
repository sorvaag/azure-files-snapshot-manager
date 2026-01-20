namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Root configuration for snapshot management.
/// </summary>
public class SnapshotConfiguration
{
    public string Version { get; set; } = "1.0";
    public GlobalSettings GlobalSettings { get; set; } = new();
    public List<FileShareConfiguration> FileShares { get; set; } = [];
}
