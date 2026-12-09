using ErpSync.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Ingest;

public sealed class ItemIngester(CloudDbContext db, TimeProvider clock) : TableIngester<Item>(db, clock)
{
    public override string Table => "Item";

    protected override string KeyOf(Item row) => row.ItemCode;

    protected override string KeyOf(IReadOnlyDictionary<string, string> key) => KeyPart(key, "ItemCode");

    protected override Item Create(IReadOnlyDictionary<string, string> key) =>
        new() { ItemCode = KeyPart(key, "ItemCode") };

    protected override void CopyValues(RowValues values, Item row)
    {
        row.Description = values.String("Description");
        row.ProductLine = values.String("ProductLine");
        row.Category = values.String("Category");
        row.Brand = values.NullableString("Brand");
        row.UnitOfMeasure = values.String("UnitOfMeasure");
        row.CasePack = values.Int("CasePack");
        row.UpcCode = values.NullableString("UpcCode");
        row.Weight = values.NullableDecimal("Weight");
        row.StandardCost = values.Decimal("StandardCost");
        row.ListPrice = values.Decimal("ListPrice");
        row.Status = values.String("Status");
        row.Taxable = values.Bool("Taxable");
    }

    protected override Task<List<Item>> LoadExistingAsync(IReadOnlyList<IngestChange> changes, CancellationToken cancellationToken)
    {
        var codes = changes.Select(c => KeyOf(c.Key)).Distinct().ToList();

        // EF turns codes.Contains(...) into SQL: WHERE ItemCode IN (...the list...).
        return Db.Items.Where(i => codes.Contains(i.ItemCode)).ToListAsync(cancellationToken);
    }
}
