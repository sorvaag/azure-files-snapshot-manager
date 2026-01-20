using Azure.Demos.StorageManager.Core.Policies;
using Azure.Demos.StorageManager.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Azure.Demos.StorageManager.Core.Extensions;

/// <summary>
/// Extension methods for configuring snapshot management services.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds snapshot management services to the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureClientOptions">Optional configuration for file share client options.</param>
    /// <param name="configureProviderOptions">Optional configuration for configuration provider options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddSnapshotManagement(
        this IServiceCollection services,
        Action<FileShareClientOptions>? configureClientOptions = null,
        Action<ConfigurationProviderOptions>? configureProviderOptions = null)
    {
        // Configure options
        if (configureClientOptions != null)
        {
            services.Configure(configureClientOptions);
        }
        else
        {
            services.Configure<FileShareClientOptions>(_ => { });
        }

        if (configureProviderOptions != null)
        {
            services.Configure(configureProviderOptions);
        }
        else
        {
            services.Configure<ConfigurationProviderOptions>(_ => { });
        }

        // Register services
        services.AddSingleton<IFileShareClientFactory, FileShareClientFactory>();
        services.AddSingleton<IRetentionPolicyEvaluator, RetentionPolicyEvaluator>();
        services.AddSingleton<ISnapshotManager, SnapshotManager>();
        services.AddSingleton<ISnapshotConfigurationProvider, BlobConfigurationProvider>();

        return services;
    }
}
