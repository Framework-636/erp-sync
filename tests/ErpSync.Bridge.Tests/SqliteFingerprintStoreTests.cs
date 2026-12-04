using ErpSync.Bridge.Detection;
using ErpSync.Bridge.State;
using Microsoft.Data.Sqlite;

namespace ErpSync.Bridge.Tests;

public class SqliteFingerprintStoreTests : IDisposable
{
    // Each test gets its own throwaway file in the temp folder.
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"erp-sync-test-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Empty_store_loads_nothing()
    {
        var store = new SqliteFingerprintStore(_path);

        Assert.Empty(await store.LoadAsync("Item", default));
    }

    [Fact]
    public async Task Fingerprints_survive_a_restart()
    {
        var first = new SqliteFingerprintStore(_path);
        await first.ApplyAsync("Item",
            [new RowChange(ChangeKind.Insert, "A", "1"), new RowChange(ChangeKind.Insert, "B", "2")], default);

        // A brand-new store on the same file stands in for "the bridge restarted".
        var second = new SqliteFingerprintStore(_path);
        var loaded = await second.LoadAsync("Item", default);

        Assert.Equal(2, loaded.Count);
        Assert.Equal("1", loaded["A"]);
        Assert.Equal("2", loaded["B"]);
    }

    [Fact]
    public async Task Updates_overwrite_and_deletes_remove()
    {
        var store = new SqliteFingerprintStore(_path);
        await store.ApplyAsync("Item",
            [new RowChange(ChangeKind.Insert, "A", "1"), new RowChange(ChangeKind.Insert, "B", "2")], default);

        await store.ApplyAsync("Item",
            [new RowChange(ChangeKind.Update, "A", "9"), new RowChange(ChangeKind.Delete, "B", null)], default);

        var loaded = await store.LoadAsync("Item", default);
        Assert.Single(loaded);
        Assert.Equal("9", loaded["A"]);
    }

    [Fact]
    public async Task Tables_are_kept_apart()
    {
        var store = new SqliteFingerprintStore(_path);
        await store.ApplyAsync("Item", [new RowChange(ChangeKind.Insert, "A", "1")], default);

        Assert.Empty(await store.LoadAsync("ItemWarehouse", default));
    }

    public void Dispose()
    {
        // SQLite keeps files open in a pool for speed; release them so the file can be deleted.
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }
}
