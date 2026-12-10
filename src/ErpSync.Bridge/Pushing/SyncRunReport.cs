namespace ErpSync.Bridge.Pushing;

/// <summary>
/// How one table's sync went in one cycle. Sent to POST /api/sync-runs, the same shape as the API's SyncRunDto.
/// RunId is made here, so if the report is sent twice the API can tell and save it once.
/// </summary>
public sealed record SyncRunReport(
    Guid RunId,
    string Table,
    DateTimeOffset StartedAt,
    int DurationMs,
    int RowsRead,
    int Inserts,
    int Updates,
    int Deletes,
    long? Revision,
    string? Error);

/// <summary>The API's answer to a list of run reports.</summary>
public sealed record RunReportResult(int Saved);
