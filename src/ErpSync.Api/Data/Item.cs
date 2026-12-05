using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Data;

/// <summary>
/// The cloud copy of one ERP item. Only the columns the bridge reads (see the bridge's
/// appsettings.json) are here, plus three sync columns at the bottom.
/// Sizes and types match the stand-in ERP, so every value fits without rounding.
/// </summary>
public class Item : ISyncedRow
{
    [Key]
    [MaxLength(30)]
    public string ItemCode { get; set; } = "";

    [MaxLength(100)]
    public string Description { get; set; } = "";

    [MaxLength(10)]
    public string ProductLine { get; set; } = "";

    [MaxLength(30)]
    public string Category { get; set; } = "";

    [MaxLength(50)]
    public string? Brand { get; set; }

    [MaxLength(10)]
    public string UnitOfMeasure { get; set; } = "";

    public int CasePack { get; set; }

    [MaxLength(14)]
    public string? UpcCode { get; set; }

    [Precision(10, 3)]
    public decimal? Weight { get; set; }

    [Precision(19, 4)]
    public decimal StandardCost { get; set; }

    [Precision(19, 4)]
    public decimal ListPrice { get; set; }

    // A = active, I = inactive, D = discontinued. char(1) like the ERP: one byte, always one letter.
    [Column(TypeName = "char(1)")]
    public string Status { get; set; } = "A";

    public bool Taxable { get; set; }

    // --- Sync columns (see ISyncedRow) ---
    public long Revision { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
}
