namespace ErpSync.Bridge.Pushing;

/// <summary>
/// One request to POST /api/ingest: some of one table's changes from one cycle, all with the same revision.
/// Serialized to the same JSON shape the API's IngestBatch reads (property names become camelCase).
/// </summary>
public sealed record PushBatch(string Table, long Revision, IReadOnlyList<PushChange> Changes);

/// <summary>
/// One changed row. Kind is "Insert", "Update" or "Delete". Key names each key column.
/// Values is the row as read from the ERP (key columns included), or null for a delete.
/// </summary>
public sealed record PushChange(
    string Kind,
    IReadOnlyDictionary<string, string> Key,
    IReadOnlyDictionary<string, object?>? Values);

/// <summary>The API's answer to one batch.</summary>
public sealed record PushResult(int Applied, int Skipped);
