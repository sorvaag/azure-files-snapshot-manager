using Azure.Demos.StorageManager.Core.Models;

namespace Azure.Demos.StorageManager.Core.Policies;

/// <summary>
/// Interface for evaluating retention policies.
/// </summary>
public interface IRetentionPolicyEvaluator
{
    /// <summary>
    /// Evaluates which snapshots should be deleted based on the retention policy.
    /// </summary>
    /// <param name="snapshots">List of current snapshots.</param>
    /// <param name="policy">Retention policy to apply.</param>
    /// <param name="minRetainedSnapshots">Minimum number of snapshots to always retain.</param>
    /// <returns>List of snapshots to delete.</returns>
    IReadOnlyList<SnapshotInfo> EvaluateRetentionPolicy(
        IReadOnlyList<SnapshotInfo> snapshots,
        RetentionPolicy policy,
        int minRetainedSnapshots);
}
