namespace Azure.Demos.StorageManager.Core.Models;

/// <summary>
/// Retry policy settings for transient failures.
/// </summary>
public class RetryPolicySettings
{
    public int MaxRetries { get; set; } = 3;
    public int RetryDelaySeconds { get; set; } = 5;
    public string RetryStrategy { get; set; } = "exponential";
}
