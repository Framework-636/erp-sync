using ErpSync.Bridge.Detection;

namespace ErpSync.Bridge.State;

/// <summary>
/// Remembers each row's fingerprint between cycles (and between restarts),
/// so the bridge knows what "last time" looked like.
/// </summary>
public interface IFingerprintStore
{
    /// <summary>All saved fingerprints for one table, as row key => fingerprint. Empty on the very first run.</summary>
    Task<Dictionary<string, string>> LoadAsync(string table, CancellationToken cancellationToken);

    /// <summary>Saves a cycle's changes: inserts and updates are written, deletes are removed. All or nothing.</summary>
    Task ApplyAsync(string table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken);

    /// <summary>
    /// The revision number for the next push. Saved before it's returned, and never goes down,
    /// even across restarts. The API uses it to ignore resends and stale changes (#36).
    /// </summary>
    Task<long> NextRevisionAsync(CancellationToken cancellationToken);
}
