using System.Diagnostics;
using ErpSync.Bridge.Detection;
using ErpSync.Bridge.Fingerprinting;
using ErpSync.Bridge.Pushing;
using ErpSync.Bridge.Reading;
using ErpSync.Bridge.State;
using Microsoft.Extensions.Options;

namespace ErpSync.Bridge;

/// <summary>
/// The bridge's main loop. Every cycle, for each table:
///   read rows -> fingerprint them -> load last cycle's fingerprints -> compare -> log -> push to the API -> save.
/// A failed cycle is logged and the next one tries again; only Ctrl+C (or a service stop) ends the loop.
/// </summary>
public class Worker(
    IErpReader erpReader,
    IFingerprintStore store,
    IngestClient ingestClient,
    IOptions<BridgeOptions> options,
    ILogger<Worker> logger) : BackgroundService
{
    // How many example changes to print per table each cycle. The first run finds every row
    // as an insert (about 15,000), and printing them all would bury everything else.
    private const int ExamplesToLog = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;

        foreach (var table in settings.Tables)
        {
            logger.LogInformation("Watching {Table}: key ({Keys}), {Count} columns",
                table.Name, string.Join(", ", table.KeyColumns), table.Columns.Length);
        }

        // PeriodicTimer ticks every N seconds, measured from start to start, so a slow cycle
        // doesn't push every later cycle back. Run one cycle right away, then on each tick.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.IntervalSeconds));
        do
        {
            try
            {
                await RunCycleAsync(settings.Tables, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break; // Shutting down: not an error.
            }
            catch (Exception ex)
            {
                // The database is down, the network blipped, etc. Log it and try again next tick.
                // Nothing was saved for the failed table, so its changes will be found next time.
                logger.LogError(ex, "Cycle failed; will retry in {Seconds}s", settings.IntervalSeconds);
            }
        }
        while (await WaitForNextTickAsync(timer, stoppingToken));

        logger.LogInformation("Bridge stopped");
    }

    private async Task RunCycleAsync(IEnumerable<TableDefinition> tables, CancellationToken cancellationToken)
    {
        foreach (var table in tables)
        {
            var stopwatch = Stopwatch.StartNew();

            var rows = await erpReader.ReadTableAsync(table, cancellationToken);
            var current = rows.ToDictionary(r => r.Key, RowFingerprinter.Compute);
            var rowsByKey = rows.ToDictionary(r => r.Key);
            var previous = await store.LoadAsync(table.Name, cancellationToken);

            var changes = ChangeDetector.Compare(previous, current);

            if (changes.Count == 0)
            {
                logger.LogInformation("{Table}: {Rows} rows, no changes ({Ms} ms)",
                    table.Name, rows.Count, stopwatch.ElapsedMilliseconds);
                continue;
            }

            logger.LogInformation(
                "{Table}: {Rows} rows, {Inserts} inserts, {Updates} updates, {Deletes} deletes ({Ms} ms)",
                table.Name, rows.Count,
                changes.Count(c => c.Kind == ChangeKind.Insert),
                changes.Count(c => c.Kind == ChangeKind.Update),
                changes.Count(c => c.Kind == ChangeKind.Delete),
                stopwatch.ElapsedMilliseconds);

            foreach (var change in changes.Take(ExamplesToLog))
            {
                logger.LogInformation("  {Kind} {Table} {Key}", change.Kind, table.Name, change.Key);
            }

            if (changes.Count > ExamplesToLog)
            {
                logger.LogInformation("  ...and {More} more", changes.Count - ExamplesToLog);
            }

            // Push to the API. If any request fails (API down, network, 401, 500), this throws,
            // the cycle is logged as failed, and the save below never runs. Next cycle finds the
            // same changes again and resends them with a newer revision. That's the retry (#38).
            var revision = await store.NextRevisionAsync(cancellationToken);
            var batches = BatchBuilder.Build(table, changes, rowsByKey, revision, options.Value.PushBatchSize);
            int applied = 0, skipped = 0;
            foreach (var batch in batches)
            {
                var result = await ingestClient.PushAsync(batch, cancellationToken);
                applied += result.Applied;
                skipped += result.Skipped;
            }

            logger.LogInformation("{Table}: pushed revision {Revision} in {Requests} request(s): {Applied} applied, {Skipped} skipped",
                table.Name, revision, batches.Count, applied, skipped);

            // Save last, only once the cloud has the changes.
            await store.ApplyAsync(table.Name, changes, cancellationToken);
        }
    }

    // WaitForNextTickAsync throws when Ctrl+C cancels it; turn that into "stop looping".
    private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
