using ErpSync.Api.Dashboard;
using ErpSync.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Tests;

/// <summary>The dashboard's read queries, against EF Core's in-memory database (like IngestTests).</summary>
public class DashboardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private readonly CloudDbContext _db = new(new DbContextOptionsBuilder<CloudDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    // A clock stuck at "Now", so "seconds behind" comes out the same every time the test runs.
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private DashboardQueries Queries() => new(_db, new FixedClock());

    private static SyncRun Run(string table, DateTimeOffset startedAt, int durationMs = 1000, string? error = null) => new()
    {
        RunId = Guid.NewGuid(),
        TableName = table,
        StartedAt = startedAt,
        DurationMs = durationMs,
        Error = error,
        ReceivedAt = startedAt,
    };

    [Fact]
    public async Task Table_status_counts_rows_and_measures_time_since_last_good_run()
    {
        _db.Items.AddRange(
            new Item { ItemCode = "A100", SyncedAt = Now },
            new Item { ItemCode = "A200", SyncedAt = Now },
            new Item { ItemCode = "A300", SyncedAt = Now, DeletedAt = Now });
        _db.SyncRuns.AddRange(
            Run("Item", Now.AddSeconds(-30), durationMs: 2000),           // good, finished 28 s ago
            Run("Item", Now.AddSeconds(-10), error: "API unreachable"));  // newest, failed
        await _db.SaveChangesAsync();

        var item = (await Queries().GetTableStatusAsync(default)).Single(t => t.Table == "Item");

        Assert.Equal(2, item.RowCount);
        Assert.Equal(1, item.DeletedCount);
        Assert.Equal(28, item.SecondsBehind);
        Assert.Equal(Now.AddSeconds(-10), item.LastRunAt);
        Assert.Equal("API unreachable", item.LastError);
    }

    [Fact]
    public async Task Table_with_no_runs_yet_has_no_sync_time()
    {
        var status = await Queries().GetTableStatusAsync(default);

        Assert.Equal(["Item", "ItemWarehouse"], status.Select(t => t.Table));
        Assert.All(status, t =>
        {
            Assert.Equal(0, t.RowCount);
            Assert.Null(t.LastSuccessAt);
            Assert.Null(t.SecondsBehind);
        });
    }

    [Fact]
    public async Task Recent_changes_merge_both_tables_newest_first()
    {
        _db.Items.Add(new Item { ItemCode = "A100", Description = "Widget", SyncedAt = Now.AddSeconds(-20) });
        _db.ItemWarehouses.AddRange(
            new ItemWarehouse { ItemCode = "A100", WarehouseCode = "MAIN", QuantityOnHand = 12.5m, SyncedAt = Now.AddSeconds(-5) },
            new ItemWarehouse { ItemCode = "A100", WarehouseCode = "EAST", SyncedAt = Now.AddSeconds(-60), DeletedAt = Now });
        await _db.SaveChangesAsync();

        var changes = await Queries().GetRecentChangesAsync(take: 2, default);

        Assert.Equal(2, changes.Count);
        Assert.Equal("A100 / MAIN", changes[0].Key);
        Assert.Equal("On hand 12.5", changes[0].Summary);
        Assert.Equal("Widget", changes[1].Summary);
    }

    [Fact]
    public async Task Failures_list_only_runs_with_an_error_newest_first()
    {
        _db.SyncRuns.AddRange(
            Run("Item", Now.AddMinutes(-3), error: "Timeout"),
            Run("Item", Now.AddMinutes(-2)),
            Run("ItemWarehouse", Now.AddMinutes(-1), error: "401 Unauthorized"));
        await _db.SaveChangesAsync();

        var failures = await Queries().GetFailuresAsync(take: 20, default);

        Assert.Equal(["401 Unauthorized", "Timeout"], failures.Select(f => f.Error));
    }

    [Fact]
    public async Task Take_is_capped_so_one_request_cannot_ask_for_everything()
    {
        for (var i = 0; i < DashboardQueries.MaxTake + 10; i++)
        {
            _db.SyncRuns.Add(Run("Item", Now.AddSeconds(-i), error: "x"));
        }
        await _db.SaveChangesAsync();

        var failures = await Queries().GetFailuresAsync(take: 100_000, default);

        Assert.Equal(DashboardQueries.MaxTake, failures.Count);
    }
}
