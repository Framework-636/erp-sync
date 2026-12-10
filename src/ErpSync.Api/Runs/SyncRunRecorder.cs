using ErpSync.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Runs;

/// <summary>One run report as the bridge sends it.</summary>
public sealed record SyncRunDto(
    Guid RunId,
    string Table,
    DateTimeOffset StartedAt,
    int DurationMs,
    int RowsRead,
    int Inserts,
    int Updates,
    int Deletes,
    long? Revision,
    string? Error);

/// <summary>Saves the bridge's run reports, skipping any it already has (safe to resend, like ingest).</summary>
public sealed class SyncRunRecorder(CloudDbContext db, TimeProvider clock)
{
    public async Task<int> SaveAsync(IReadOnlyList<SyncRunDto> runs, CancellationToken cancellationToken)
    {
        var ids = runs.Select(r => r.RunId).ToList();

        // Which of these did we already save? (The bridge resends if our last "OK" got lost.)
        var seen = (await db.SyncRuns
                .Where(r => ids.Contains(r.RunId))
                .Select(r => r.RunId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var now = clock.GetUtcNow();
        var saved = 0;

        foreach (var run in runs)
        {
            // HashSet.Add returns false if the id is already in the set: already saved, or twice in this list.
            if (!seen.Add(run.RunId))
            {
                continue;
            }

            db.SyncRuns.Add(new SyncRun
            {
                RunId = run.RunId,
                TableName = Cut(run.Table, 50),
                StartedAt = run.StartedAt,
                DurationMs = run.DurationMs,
                RowsRead = run.RowsRead,
                Inserts = run.Inserts,
                Updates = run.Updates,
                Deletes = run.Deletes,
                Revision = run.Revision,
                Error = run.Error is null ? null : Cut(run.Error, 2000),
                ReceivedAt = now,
            });
            saved++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return saved;
    }

    // Long error messages are cut to fit the column instead of failing the whole save.
    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];
}
