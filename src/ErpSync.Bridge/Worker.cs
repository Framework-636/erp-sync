using ErpSync.Bridge.Reading;
using Microsoft.Extensions.Options;

namespace ErpSync.Bridge;

public class Worker(IErpReader erpReader, IOptions<BridgeOptions> options, ILogger<Worker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tables = options.Value.Tables;

        foreach (var table in tables)
        {
            logger.LogInformation("Watching {Table}: key ({Keys}), {Count} columns",
                table.Name, string.Join(", ", table.KeyColumns), table.Columns.Length);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var table in tables)
            {
                var rows = await erpReader.ReadTableAsync(table, stoppingToken);
                logger.LogInformation("Read {Count} rows from {Table}", rows.Count, table.Name);
            }

            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }
    }
}
