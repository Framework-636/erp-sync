using System.Text.Json;
using ErpSync.Api.Data;
using ErpSync.Api.Ingest;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Tests;

/// <summary>The "only if newer" rule: resending is harmless, and old data never wins.</summary>
public class IngestRetryTests
{
    private readonly CloudDbContext _db = new(new DbContextOptionsBuilder<CloudDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private ItemWarehouseIngester Ingester() => new(_db, TimeProvider.System);

    private static Dictionary<string, string> Key() =>
        new() { ["ItemCode"] = "A100", ["WarehouseCode"] = "MAIN" };

    private static IngestBatch Upsert(long revision, decimal onHand) =>
        new("ItemWarehouse", revision, [new IngestChange(IngestKind.Update, Key(), Quantities(onHand))]);

    private static IngestBatch Delete(long revision) =>
        new("ItemWarehouse", revision, [new IngestChange(IngestKind.Delete, Key(), null)]);

    private static Dictionary<string, JsonElement> Quantities(decimal onHand) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(new
        {
            QuantityOnHand = onHand,
            QuantityOnSalesOrder = 0m,
            QuantityOnPurchaseOrder = 0m,
            QuantityBackordered = 0m,
            ReorderPoint = 5m,
        }))!;

    private ItemWarehouse Saved() => _db.ItemWarehouses.AsNoTracking().Single();

    [Fact]
    public async Task Same_batch_twice_changes_nothing_the_second_time()
    {
        var batch = Upsert(5, 10);
        await Ingester().ApplyAsync(batch, default);
        var syncedAt = Saved().SyncedAt;

        var second = await Ingester().ApplyAsync(batch, default);

        Assert.Equal(new IngestResult(0, 1), second);
        Assert.Equal(syncedAt, Saved().SyncedAt); // not even touched
    }

    [Fact]
    public async Task Older_revision_is_ignored()
    {
        await Ingester().ApplyAsync(Upsert(5, 10), default);

        var result = await Ingester().ApplyAsync(Upsert(4, 99), default);

        Assert.Equal(new IngestResult(0, 1), result);
        Assert.Equal(10m, Saved().QuantityOnHand);
        Assert.Equal(5, Saved().Revision);
    }

    [Fact]
    public async Task Older_update_cannot_bring_a_deleted_row_back()
    {
        await Ingester().ApplyAsync(Upsert(5, 10), default);
        await Ingester().ApplyAsync(Delete(6), default);

        await Ingester().ApplyAsync(Upsert(5, 10), default); // a late copy of the first batch

        Assert.NotNull(Saved().DeletedAt);
    }

    [Fact]
    public async Task Newer_insert_after_a_delete_brings_the_row_back()
    {
        await Ingester().ApplyAsync(Upsert(5, 10), default);
        await Ingester().ApplyAsync(Delete(6), default);

        await Ingester().ApplyAsync(Upsert(7, 3), default);

        Assert.Null(Saved().DeletedAt);
        Assert.Equal(3m, Saved().QuantityOnHand);
    }
}
