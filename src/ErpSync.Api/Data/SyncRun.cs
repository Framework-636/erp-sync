using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Data;

/// <summary>
/// One table's sync in one bridge cycle: what was found, how long it took, and whether it worked.
/// Feeds the M4 dashboard's per-table status and failures views.
/// </summary>
[Index(nameof(RunId), IsUnique = true)]          // the bridge's own id for the run: stops duplicates on resend
[Index(nameof(TableName), nameof(StartedAt))]    // "latest runs for this table", for the dashboard
public class SyncRun
{
    /// <summary>The database's own number for the row (1, 2, 3...), assigned by SQL Server.</summary>
    public long Id { get; set; }

    /// <summary>A unique id the bridge gives the run, so a report sent twice is only saved once.</summary>
    public Guid RunId { get; set; }

    [MaxLength(50)]
    public string TableName { get; set; } = "";

    public DateTimeOffset StartedAt { get; set; }

    public int DurationMs { get; set; }

    public int RowsRead { get; set; }

    public int Inserts { get; set; }

    public int Updates { get; set; }

    public int Deletes { get; set; }

    /// <summary>The revision pushed, or null when there was nothing to push (or it failed before getting one).</summary>
    public long? Revision { get; set; }

    /// <summary>Null when the run worked; otherwise what went wrong.</summary>
    [MaxLength(2000)]
    public string? Error { get; set; }

    /// <summary>When the API got the report. Can be much later than StartedAt if the API was down.</summary>
    public DateTimeOffset ReceivedAt { get; set; }
}
