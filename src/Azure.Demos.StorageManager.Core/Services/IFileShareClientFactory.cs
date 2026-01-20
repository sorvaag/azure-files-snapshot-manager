using Azure.Storage.Files.Shares;

namespace Azure.Demos.StorageManager.Core.Services;

/// <summary>
/// Factory interface for creating Azure File Share clients.
/// </summary>
public interface IFileShareClientFactory
{
    /// <summary>
    /// Creates a ShareClient for the specified storage account and file share.
    /// </summary>
    ShareClient CreateShareClient(string storageAccountName, string fileShareName);

    /// <summary>
    /// Creates a ShareServiceClient for the specified storage account.
    /// </summary>
    ShareServiceClient CreateShareServiceClient(string storageAccountName);
}
