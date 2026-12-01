using ErpSync.Bridge.Reading;

namespace ErpSync.Bridge;

public class Worker(IErpReader erpReader, ILogger<Worker> logger) : BackgroundService
{
    // Temporary: these column lists move to appsettings.json in #11.
    private static readonly TableDefinition[] Tables =
    [
        new()
        {
            Name = "Item",
            KeyColumns = ["ItemCode"],
            Columns = ["Description", "ProductLine", "Category", "Brand", "UnitOfMeasure", "CasePack",
                       "UpcCode", "Weight", "StandardCost", "ListPrice", "Status", "Taxable"],
        },
        new()
        {
            Name = "ItemWarehouse",
            KeyColumns = ["ItemCode", "WarehouseCode"],
            Columns = ["QuantityOnHand", "QuantityOnSalesOrder", "QuantityOnPurchaseOrder",
                       "QuantityBackordered", "ReorderPoint"],
        },
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var table in Tables)
            {
                var rows = await erpReader.ReadTableAsync(table, stoppingToken);
                logger.LogInformation("Read {Count} rows from {Table}", rows.Count, table.Name);
            }

            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }
    }
}
