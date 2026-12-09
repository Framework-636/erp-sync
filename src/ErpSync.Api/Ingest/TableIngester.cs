using ErpSync.Api.Data;

namespace ErpSync.Api.Ingest;

/// <summary>Saves one table's batches. The endpoint picks the ingester whose Table matches the batch.</summary>
public interface ITableIngester
{
    string Table { get; }

    Task<IngestResult> ApplyAsync(IngestBatch batch, CancellationToken cancellationToken);
}

/// <summary>
/// The part of ingest that's the same for every table: look up the existing rows, then for each change
/// insert, update or soft-delete, stamp the sync columns, and save everything in one go.
/// Each table's class (ItemIngester, ItemWarehouseIngester) only fills in what's specific to it:
/// how its key is built, how to find its rows, and which columns to copy.
/// </summary>
public abstract class TableIngester<TRow>(CloudDbContext db, TimeProvider clock) : ITableIngester
    where TRow : class, ISyncedRow
{
    // The request's database session, for the table classes to query.
    protected CloudDbContext Db { get; } = db;

    public abstract string Table { get; }

    /// <summary>The row's key as one string, e.g. "A100|MAIN", for matching changes to rows.</summary>
    protected abstract string KeyOf(TRow row);

    /// <summary>The same key string, built from a change's Key.</summary>
    protected abstract string KeyOf(IReadOnlyDictionary<string, string> key);

    /// <summary>A new, empty row with only its key columns filled in.</summary>
    protected abstract TRow Create(IReadOnlyDictionary<string, string> key);

    /// <summary>Copies the bridged columns from the change onto the row.</summary>
    protected abstract void CopyValues(RowValues values, TRow row);

    /// <summary>Loads the existing rows this batch touches, in one query rather than one per change.</summary>
    protected abstract Task<List<TRow>> LoadExistingAsync(IReadOnlyList<IngestChange> changes, CancellationToken cancellationToken);

    public async Task<IngestResult> ApplyAsync(IngestBatch batch, CancellationToken cancellationToken)
    {
        // SQL Server compares text ignoring case ("a100" and "A100" are the same key), so the lookup does too.
        var existing = new Dictionary<string, TRow>(StringComparer.OrdinalIgnoreCase);

        // Look rows up 500 changes at a time. Each code in "WHERE ItemCode IN (...)" can become a
        // query parameter, and SQL Server allows about 2,100 per query; the first sync sends ~15,000 changes.
        foreach (var chunk in batch.Changes.Chunk(500))
        {
            foreach (var row in await LoadExistingAsync(chunk, cancellationToken))
            {
                existing[KeyOf(row)] = row;
            }
        }

        var now = clock.GetUtcNow();
        int applied = 0, skipped = 0;

        foreach (var change in batch.Changes)
        {
            var key = KeyOf(change.Key);
            existing.TryGetValue(key, out var row);

            // The "only if newer" rule. A row we already hold at this revision or a later one wins:
            //  - the same batch sent twice (the first reply got lost) changes nothing the second time;
            //  - a late, older batch can't overwrite newer data, or bring a deleted row back to life.
            if (row is not null && batch.Revision <= row.Revision)
            {
                skipped++;
                continue;
            }

            if (change.Kind == IngestKind.Delete)
            {
                if (row is null)
                {
                    skipped++; // We never had this row, so there's nothing to mark deleted.
                    continue;
                }

                // Soft delete: keep the row, mark when it went away.
                row.DeletedAt = now;
            }
            else
            {
                if (change.Values is null)
                {
                    throw new IngestException($"{change.Kind} of {Table} {key} has no values.");
                }

                // Insert and Update are handled the same way: "make the row look like this".
                // If the row is missing (first sync, or the API's database was reset), create it.
                if (row is null)
                {
                    row = Create(change.Key);
                    Db.Add(row);
                    existing[key] = row;
                }

                CopyValues(new RowValues(change.Values), row);
                row.DeletedAt = null; // A row that was deleted and came back is alive again.
            }

            row.Revision = batch.Revision;
            row.SyncedAt = now;
            applied++;
        }

        // One SaveChanges = one database transaction: the whole batch is saved, or none of it.
        await Db.SaveChangesAsync(cancellationToken);
        return new IngestResult(applied, skipped);
    }

    /// <summary>Reads one key column from a change, or explains which one is missing.</summary>
    protected static string KeyPart(IReadOnlyDictionary<string, string> key, string column) =>
        key.FirstOrDefault(k => string.Equals(k.Key, column, StringComparison.OrdinalIgnoreCase)).Value
        ?? throw new IngestException($"Key column '{column}' is missing.");
}
