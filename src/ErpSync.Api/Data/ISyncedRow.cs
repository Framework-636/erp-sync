namespace ErpSync.Api.Data;

/// <summary>
/// The three columns every synced table has. Sharing them through an interface lets the
/// ingest code (#32, #36) apply the "only if newer" rule the same way to every table.
/// </summary>
public interface ISyncedRow
{
    /// <summary>
    /// The bridge cycle that last wrote this row. Only ever goes up.
    /// A change is saved only if its revision is higher than this (#36).
    /// </summary>
    long Revision { get; set; }

    /// <summary>
    /// When the row disappeared from the ERP, or null while it still exists.
    /// A "soft delete": the row stays, marked, instead of being removed.
    /// </summary>
    DateTimeOffset? DeletedAt { get; set; }

    /// <summary>When the API last wrote this row. Feeds "recent changes" on the dashboard (M4).</summary>
    DateTimeOffset SyncedAt { get; set; }
}
