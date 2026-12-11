namespace ErpSync.Api.Dashboard;

// The shapes the dashboard endpoints send back as JSON. Records are a short way to write
// "a class that just holds these values". ASP.NET Core turns the names into camelCase JSON
// (RowCount -> rowCount), which is what the TypeScript side will expect.

/// <summary>One synced table's health, for the per-table status view (#50).</summary>
public sealed record TableStatus(
    string Table,
    int RowCount,                       // rows that still exist in the ERP (not soft-deleted)
    int DeletedCount,                   // rows marked deleted
    DateTimeOffset? LastSuccessAt,      // when the last successful run finished; null if none yet
    double? SecondsBehind,              // now minus LastSuccessAt; null if none yet
    DateTimeOffset? LastRunAt,          // when the most recent run (good or bad) started
    string? LastError);                 // that run's error, or null if it worked

/// <summary>One recently written row, for the recent changes list (#52).</summary>
public sealed record RecentChange(
    string Table,
    string Key,                         // "A100", or "A100 / MAIN" for a two-column key
    string Summary,                     // a short human description of the row
    bool Deleted,
    long Revision,
    DateTimeOffset SyncedAt);

/// <summary>One failed run, for the failures view (#54).</summary>
public sealed record FailedRun(
    Guid RunId,
    string Table,
    DateTimeOffset StartedAt,
    int DurationMs,
    string Error,
    DateTimeOffset ReceivedAt);
