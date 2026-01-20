using Azure.Demos.StorageManager.Core.Models;

namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Interface for loading snapshot configuration.
/// </summary>
public interface ISnapshotConfigurationProvider
{
    /// <summary>
    /// Loads the snapshot configuration.
    /// </summary>
    Task<SnapshotConfiguration> LoadConfigurationAsync(CancellationToken cancellationToken = default);
}
