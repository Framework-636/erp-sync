using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Data;

/// <summary>
/// The cloud copy of one item's quantities in one warehouse.
/// The key is two columns together, like the ERP: (ItemCode, WarehouseCode).
/// </summary>
[PrimaryKey(nameof(ItemCode), nameof(WarehouseCode))]
public class ItemWarehouse : ISyncedRow
{
    [MaxLength(30)]
    public string ItemCode { get; set; } = "";

    [MaxLength(4)]
    public string WarehouseCode { get; set; } = "";

    [Precision(16, 3)]
    public decimal QuantityOnHand { get; set; }

    [Precision(16, 3)]
    public decimal QuantityOnSalesOrder { get; set; }

    [Precision(16, 3)]
    public decimal QuantityOnPurchaseOrder { get; set; }

    [Precision(16, 3)]
    public decimal QuantityBackordered { get; set; }

    [Precision(16, 3)]
    public decimal ReorderPoint { get; set; }

    // --- Sync columns (see ISyncedRow) ---
    public long Revision { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
}
