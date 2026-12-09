using ErpSync.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Ingest;

public sealed class ItemWarehouseIngester(CloudDbContext db, TimeProvider clock) : TableIngester<ItemWarehouse>(db, clock)
{
    public override string Table => "ItemWarehouse";

    // Same "|" joining the bridge uses for its keys.
    protected override string KeyOf(ItemWarehouse row) => $"{row.ItemCode}|{row.WarehouseCode}";

    protected override string KeyOf(IReadOnlyDictionary<string, string> key) =>
        $"{KeyPart(key, "ItemCode")}|{KeyPart(key, "WarehouseCode")}";

    protected override ItemWarehouse Create(IReadOnlyDictionary<string, string> key) => new()
    {
        ItemCode = KeyPart(key, "ItemCode"),
        WarehouseCode = KeyPart(key, "WarehouseCode"),
    };

    protected override void CopyValues(RowValues values, ItemWarehouse row)
    {
        row.QuantityOnHand = values.Decimal("QuantityOnHand");
        row.QuantityOnSalesOrder = values.Decimal("QuantityOnSalesOrder");
        row.QuantityOnPurchaseOrder = values.Decimal("QuantityOnPurchaseOrder");
        row.QuantityBackordered = values.Decimal("QuantityBackordered");
        row.ReorderPoint = values.Decimal("ReorderPoint");
    }

    protected override Task<List<ItemWarehouse>> LoadExistingAsync(IReadOnlyList<IngestChange> changes, CancellationToken cancellationToken)
    {
        // Filter by item code only (one simple IN list). That can load a few extra warehouses
        // for the same items, which is harmless: the dictionary lookup only uses the ones it needs.
        var codes = changes.Select(c => KeyPart(c.Key, "ItemCode")).Distinct().ToList();
        return Db.ItemWarehouses.Where(w => codes.Contains(w.ItemCode)).ToListAsync(cancellationToken);
    }
}
