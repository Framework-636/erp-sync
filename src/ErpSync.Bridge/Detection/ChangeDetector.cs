namespace ErpSync.Bridge.Detection;

/// <summary>
/// Compares last cycle's fingerprints with this cycle's and lists what changed.
/// Both inputs are "row key => fingerprint".
///   key only in current           -> Insert
///   key in both, fingerprint differs -> Update
///   key only in previous          -> Delete
///   key in both, same fingerprint -> nothing (most rows, most of the time)
/// No database, no clock, no files: the same inputs always give the same output, which makes it easy to test.
/// </summary>
public static class ChangeDetector
{
    public static IReadOnlyList<RowChange> Compare(
        IReadOnlyDictionary<string, string> previous,
        IReadOnlyDictionary<string, string> current)
    {
        var changes = new List<RowChange>();

        foreach (var (key, fingerprint) in current)
        {
            if (!previous.TryGetValue(key, out var oldFingerprint))
            {
                changes.Add(new RowChange(ChangeKind.Insert, key, fingerprint));
            }
            else if (oldFingerprint != fingerprint)
            {
                changes.Add(new RowChange(ChangeKind.Update, key, fingerprint));
            }
        }

        foreach (var key in previous.Keys)
        {
            if (!current.ContainsKey(key))
            {
                changes.Add(new RowChange(ChangeKind.Delete, key, null));
            }
        }

        // Sort by key so the list comes out in the same order every time.
        return changes.OrderBy(c => c.Key, StringComparer.Ordinal).ToList();
    }
}
