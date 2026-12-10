using ErpSync.Bridge.Pushing;
using ErpSync.Bridge.State;
using Microsoft.Data.Sqlite;

namespace ErpSync.Bridge.Tests;

public class SqliteRunQueueTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"erp-sync-test-{Guid.NewGuid():N}.db");

    private static SyncRunReport Report(string table, string? error = null) => new(
        Guid.NewGuid(), table, DateTimeOffset.UtcNow, 50, 100, 1, 2, 0, 7, error);

    [Fact]
    public async Task Reports_come_back_oldest_first()
    {
        var queue = new SqliteRunQueue(_path);
        await queue.EnqueueAsync(Report("Item"), default);
        await queue.EnqueueAsync(Report("ItemWarehouse", "API down"), default);

        var pending = await queue.LoadAsync(500, default);

        Assert.Equal(new[] { "Item", "ItemWarehouse" }, pending.Select(p => p.Report.Table));
        Assert.Equal("API down", pending[1].Report.Error);
    }

    [Fact]
    public async Task Reports_survive_a_restart_until_deleted()
    {
        var report = Report("Item");
        await new SqliteRunQueue(_path).EnqueueAsync(report, default);

        // A new queue on the same file stands in for "the bridge restarted while the API was down".
        var reopened = new SqliteRunQueue(_path);
        var pending = await reopened.LoadAsync(500, default);
        Assert.Equal(report, Assert.Single(pending).Report);

        await reopened.DeleteAsync([pending[0].Id], default);
        Assert.Empty(await reopened.LoadAsync(500, default));
    }

    [Fact]
    public async Task Load_respects_the_limit()
    {
        var queue = new SqliteRunQueue(_path);
        for (var i = 0; i < 5; i++)
        {
            await queue.EnqueueAsync(Report("Item"), default);
        }

        Assert.Equal(3, (await queue.LoadAsync(3, default)).Count);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }
}
