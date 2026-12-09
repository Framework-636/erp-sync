using System.Text.Json;
using ErpSync.Api.Data;
using ErpSync.Api.Ingest;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Tests;

/// <summary>
/// Runs the real ingest code against EF Core's in-memory database: no SQL Server needed,
/// and every test gets its own empty database.
/// </summary>
public class IngestTests
{
    private readonly CloudDbContext _db = new(new DbContextOptionsBuilder<CloudDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private ItemWarehouseIngester Ingester() => new(_db, TimeProvider.System);

    private static Dictionary<string, string> Key(string item, string warehouse) =>
        new() { ["ItemCode"] = item, ["WarehouseCode"] = warehouse };

    // Builds the Values dictionary the way it arrives from JSON.
    private static Dictionary<string, JsonElement> Quantities(decimal onHand) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(new
        {
            ItemCode = "A100",
            WarehouseCode = "MAIN",
            QuantityOnHand = onHand,
            QuantityOnSalesOrder = 0m,
            QuantityOnPurchaseOrder = 0m,
            QuantityBackordered = 0m,
            ReorderPoint = 5m,
        }))!;

    private static IngestBatch Batch(long revision, params IngestChange[] changes) =>
        new("ItemWarehouse", revision, changes);

    private static IngestChange Upsert(decimal onHand, IngestKind kind = IngestKind.Insert) =>
        new(kind, Key("A100", "MAIN"), Quantities(onHand));

    private static IngestChange Delete() => new(IngestKind.Delete, Key("A100", "MAIN"), null);

    private ItemWarehouse Saved() => _db.ItemWarehouses.AsNoTracking().Single();

    [Fact]
    public async Task Insert_creates_the_row_with_its_revision()
    {
        var result = await Ingester().ApplyAsync(Batch(1, Upsert(10)), default);

        Assert.Equal(new IngestResult(1, 0), result);
        var row = Saved();
        Assert.Equal(10m, row.QuantityOnHand);
        Assert.Equal(1, row.Revision);
        Assert.Null(row.DeletedAt);
    }

    [Fact]
    public async Task Update_changes_the_values()
    {
        await Ingester().ApplyAsync(Batch(1, Upsert(10)), default);
        await Ingester().ApplyAsync(Batch(2, Upsert(7, IngestKind.Update)), default);

        Assert.Equal(7m, Saved().QuantityOnHand);
        Assert.Equal(2, Saved().Revision);
    }

    [Fact]
    public async Task Delete_keeps_the_row_and_sets_DeletedAt()
    {
        await Ingester().ApplyAsync(Batch(1, Upsert(10)), default);
        await Ingester().ApplyAsync(Batch(2, Delete()), default);

        var row = Saved();
        Assert.NotNull(row.DeletedAt);
        Assert.Equal(10m, row.QuantityOnHand); // last known values are kept
    }

    [Fact]
    public async Task Delete_of_an_unknown_row_is_skipped()
    {
        var result = await Ingester().ApplyAsync(Batch(1, Delete()), default);

        Assert.Equal(new IngestResult(0, 1), result);
        Assert.Empty(_db.ItemWarehouses);
    }

    [Fact]
    public async Task Missing_column_is_rejected_with_its_name()
    {
        var values = Quantities(10);
        values.Remove("ReorderPoint");
        var change = new IngestChange(IngestKind.Insert, Key("A100", "MAIN"), values);

        var ex = await Assert.ThrowsAsync<IngestException>(() => Ingester().ApplyAsync(Batch(1, change), default));
        Assert.Contains("ReorderPoint", ex.Message);
    }
}
