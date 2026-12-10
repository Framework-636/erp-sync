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
///   read rows -> fingerprint them -> load last cycle's fingerprints -> compare -> log -> push to the API -> save,
/// then report how each table went (#40).
/// A failed cycle is logged and the next one tries again; only Ctrl+C (or a service stop) ends the loop.
/// </summary>
public class Worker(
    IErpReader erpReader,
    IFingerprintStore store,
    IngestClient ingestClient,
    SqliteRunQueue runQueue,
    TimeProvider clock,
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
        // Each table gets its own try/catch inside SyncTableAsync, so one failing table
        // no longer stops the others, and every table gets a run report, good or bad.
        foreach (var table in tables)
        {
            var report = await SyncTableAsync(table, cancellationToken);
            await runQueue.EnqueueAsync(report, cancellationToken);
        }

        await SendRunReportsAsync(cancellationToken);
    }

    /// <summary>One table's read -> compare -> push -> save. Returns how it went instead of throwing.</summary>
    private async Task<SyncRunReport> SyncTableAsync(TableDefinition table, CancellationToken cancellationToken)
    {
        var startedAt = clock.GetUtcNow();
        var stopwatch = Stopwatch.StartNew();
        int rowsRead = 0, inserts = 0, updates = 0, deletes = 0;
        long? revision = null;

        try
        {
            var rows = await erpReader.ReadTableAsync(table, cancellationToken);
            rowsRead = rows.Count;
            var current = rows.ToDictionary(r => r.Key, RowFingerprinter.Compute);
            var rowsByKey = rows.ToDictionary(r => r.Key);
            var previous = await store.LoadAsync(table.Name, cancellationToken);

            var changes = ChangeDetector.Compare(previous, current);
            inserts = changes.Count(c => c.Kind == ChangeKind.Insert);
            updates = changes.Count(c => c.Kind == ChangeKind.Update);
            deletes = changes.Count(c => c.Kind == ChangeKind.Delete);

            if (changes.Count == 0)
            {
                logger.LogInformation("{Table}: {Rows} rows, no changes ({Ms} ms)",
                    table.Name, rows.Count, stopwatch.ElapsedMilliseconds);
                return Report(error: null);
            }

            logger.LogInformation(
                "{Table}: {Rows} rows, {Inserts} inserts, {Updates} updates, {Deletes} deletes ({Ms} ms)",
                table.Name, rows.Count, inserts, updates, deletes, stopwatch.ElapsedMilliseconds);

            foreach (var change in changes.Take(ExamplesToLog))
            {
                logger.LogInformation("  {Kind} {Table} {Key}", change.Kind, table.Name, change.Key);
            }

            if (changes.Count > ExamplesToLog)
            {
                logger.LogInformation("  ...and {More} more", changes.Count - ExamplesToLog);
            }

            // Push to the API. If any request fails (API down, network, 401, 500), this throws,
            // and the save below never runs. Next cycle finds the same changes again and resends
            // them with a newer revision. That's the retry (#38).
            revision = await store.NextRevisionAsync(cancellationToken);
            var batches = BatchBuilder.Build(table, changes, rowsByKey, revision.Value, options.Value.PushBatchSize);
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
            return Report(error: null);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The ERP database is down, the API is down, the network blipped... Nothing was saved
            // for this table, so its changes will be found again next cycle.
            logger.LogError(ex, "{Table}: sync failed; will retry in {Seconds}s", table.Name, options.Value.IntervalSeconds);
            return Report(error: ex.Message);
        }

        // Builds the report from whatever was known when the run ended (or failed).
        SyncRunReport Report(string? error) => new(
            Guid.NewGuid(), table.Name, startedAt, (int)stopwatch.ElapsedMilliseconds,
            rowsRead, inserts, updates, deletes, revision, error);
    }

    /// <summary>
    /// Sends waiting run reports, oldest first. If the API can't be reached they stay in the queue
    /// for next cycle; a missing report never stops the sync itself.
    /// </summary>
    private async Task SendRunReportsAsync(CancellationToken cancellationToken)
    {
        var pending = await runQueue.LoadAsync(500, cancellationToken);
        if (pending.Count == 0)
        {
            return;
        }

        try
        {
            await ingestClient.ReportRunsAsync(pending.Select(p => p.Report).ToList(), cancellationToken);
            await runQueue.DeleteAsync(pending.Select(p => p.Id).ToList(), cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Couldn't send {Count} run report(s); keeping them for next cycle. {Error}",
                pending.Count, ex.Message);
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
