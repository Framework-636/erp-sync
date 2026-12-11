using ErpSync.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Dashboard;

/// <summary>
/// The read-only questions the dashboard asks the cloud database. Kept out of Program.cs
/// so the endpoints stay one line each and the tests can call these directly.
/// </summary>
public sealed class DashboardQueries(CloudDbContext db, TimeProvider clock)
{
    /// <summary>The most rows any list endpoint returns, whatever "take" asks for.</summary>
    public const int MaxTake = 200;

    public async Task<IReadOnlyList<TableStatus>> GetTableStatusAsync(CancellationToken cancellationToken)
    {
        // One status per synced table. Counting is done by SQL Server (COUNT(*)), not by loading rows.
        return
        [
            await StatusAsync("Item",
                await db.Items.CountAsync(r => r.DeletedAt == null, cancellationToken),
                await db.Items.CountAsync(r => r.DeletedAt != null, cancellationToken),
                cancellationToken),
            await StatusAsync("ItemWarehouse",
                await db.ItemWarehouses.CountAsync(r => r.DeletedAt == null, cancellationToken),
                await db.ItemWarehouses.CountAsync(r => r.DeletedAt != null, cancellationToken),
                cancellationToken),
        ];
    }

    private async Task<TableStatus> StatusAsync(string table, int rowCount, int deletedCount, CancellationToken cancellationToken)
    {
        // Both lookups use the (TableName, StartedAt) index added in #40.
        var lastRun = await db.SyncRuns.AsNoTracking()
            .Where(r => r.TableName == table)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var lastSuccess = await db.SyncRuns.AsNoTracking()
            .Where(r => r.TableName == table && r.Error == null)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);

        // A run "finishes" at its start time plus its duration. The bridge reports a run every
        // cycle (every 15 s) even when nothing changed, so a healthy table stays under ~15 s behind.
        DateTimeOffset? lastSuccessAt = lastSuccess?.StartedAt.AddMilliseconds(lastSuccess.DurationMs);
        double? secondsBehind = lastSuccessAt is null
            ? null
            : Math.Max(0, Math.Round((clock.GetUtcNow() - lastSuccessAt.Value).TotalSeconds, 1));

        return new TableStatus(table, rowCount, deletedCount, lastSuccessAt, secondsBehind,
            lastRun?.StartedAt, lastRun?.Error);
    }

    public async Task<IReadOnlyList<RecentChange>> GetRecentChangesAsync(int take, CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, MaxTake);

        // Take the newest "take" rows from each table, then merge the two lists and keep the newest "take" overall.
        // Select(...) asks SQL Server for only the columns we show, not the whole row.
        var items = await db.Items.AsNoTracking()
            .OrderByDescending(r => r.SyncedAt)
            .Take(take)
            .Select(r => new RecentChange("Item", r.ItemCode, r.Description,
                r.DeletedAt != null, r.Revision, r.SyncedAt))
            .ToListAsync(cancellationToken);

        var stock = await db.ItemWarehouses.AsNoTracking()
            .OrderByDescending(r => r.SyncedAt)
            .Take(take)
            .Select(r => new { r.ItemCode, r.WarehouseCode, r.QuantityOnHand, r.DeletedAt, r.Revision, r.SyncedAt })
            .ToListAsync(cancellationToken);

        // The text for warehouse rows is built here in C#, after the query, because SQL can't format numbers the same way.
        var stockChanges = stock.Select(r => new RecentChange("ItemWarehouse",
            $"{r.ItemCode} / {r.WarehouseCode}",
            $"On hand {r.QuantityOnHand:0.###}",
            r.DeletedAt != null, r.Revision, r.SyncedAt));

        return items.Concat(stockChanges)
            .OrderByDescending(c => c.SyncedAt)
            .Take(take)
            .ToList();
    }

    public async Task<IReadOnlyList<FailedRun>> GetFailuresAsync(int take, CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, MaxTake);

        return await db.SyncRuns.AsNoTracking()
            .Where(r => r.Error != null)
            .OrderByDescending(r => r.StartedAt)
            .Take(take)
            .Select(r => new FailedRun(r.RunId, r.TableName, r.StartedAt, r.DurationMs, r.Error!, r.ReceivedAt))
            .ToListAsync(cancellationToken);
    }
}
