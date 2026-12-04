namespace ErpSync.Bridge.Detection;

public enum ChangeKind
{
    Insert,
    Update,
    Delete,
}

/// <summary>
/// One change found in a cycle. Fingerprint is the row's new fingerprint,
/// or null for a delete (the row is gone, so it has none).
/// </summary>
public sealed record RowChange(ChangeKind Kind, string Key, string? Fingerprint);
