using ErpSync.Api.Data;
using ErpSync.Api.Runs;
using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Tests;

public class SyncRunTests
{
    private readonly CloudDbContext _db = new(new DbContextOptionsBuilder<CloudDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private SyncRunRecorder Recorder() => new(_db, TimeProvider.System);

    private static SyncRunDto Run(string? error = null) => new(
        Guid.NewGuid(), "ItemWarehouse", DateTimeOffset.UtcNow, 120, 10446, 0, 3, 0, 42, error);

    [Fact]
    public async Task Runs_are_saved_with_their_counts_and_errors()
    {
        var ok = Run();
        var failed = Run(error: "Connection refused");

        var saved = await Recorder().SaveAsync([ok, failed], default);

        Assert.Equal(2, saved);
        var stored = _db.SyncRuns.AsNoTracking().OrderBy(r => r.Id).ToList();
        Assert.Equal(3, stored[0].Updates);
        Assert.Null(stored[0].Error);
        Assert.Equal("Connection refused", stored[1].Error);
    }

    [Fact]
    public async Task Sending_the_same_reports_again_saves_nothing_new()
    {
        var runs = new[] { Run(), Run() };
        await Recorder().SaveAsync(runs, default);

        var savedAgain = await Recorder().SaveAsync(runs, default);

        Assert.Equal(0, savedAgain);
        Assert.Equal(2, _db.SyncRuns.Count());
    }

    [Fact]
    public async Task Very_long_error_is_cut_to_fit_the_column()
    {
        await Recorder().SaveAsync([Run(error: new string('x', 5000))], default);

        Assert.Equal(2000, _db.SyncRuns.Single().Error!.Length);
    }
}
