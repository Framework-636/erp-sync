using System.Net;
using System.Text;
using ErpSync.Bridge.Detection;
using ErpSync.Bridge.Pushing;
using ErpSync.Bridge.Reading;
using ErpSync.Bridge.State;
using ErpSync.Shared;

namespace ErpSync.Bridge.Tests;

public class PushTests : IDisposable
{
    private const string Secret = "test-secret-that-is-at-least-32-characters-long";

    private static readonly TableDefinition Inventory = new()
    {
        Name = "ItemWarehouse",
        KeyColumns = ["ItemCode", "WarehouseCode"],
        Columns = ["QuantityOnHand"],
    };

    private static ErpRow Row(string item, string warehouse, decimal onHand) => new(
        $"{item}|{warehouse}",
        new Dictionary<string, object?> { ["ItemCode"] = item, ["WarehouseCode"] = warehouse, ["QuantityOnHand"] = onHand });

    // --- BatchBuilder ---

    [Fact]
    public void Key_is_split_back_into_named_columns()
    {
        var key = BatchBuilder.SplitKey(Inventory, "A100|MAIN");

        Assert.Equal("A100", key["ItemCode"]);
        Assert.Equal("MAIN", key["WarehouseCode"]);
    }

    [Fact]
    public void Delete_is_sent_with_its_key_and_no_values()
    {
        var batches = BatchBuilder.Build(Inventory,
            [new RowChange(ChangeKind.Delete, "A100|MAIN", null)],
            new Dictionary<string, ErpRow>(), revision: 7, batchSize: 500);

        var change = Assert.Single(Assert.Single(batches).Changes);
        Assert.Equal("Delete", change.Kind);
        Assert.Equal("MAIN", change.Key["WarehouseCode"]);
        Assert.Null(change.Values);
    }

    [Fact]
    public void Changes_are_split_into_batches_that_share_the_revision()
    {
        var rows = Enumerable.Range(1, 5).Select(i => Row($"A{i}", "MAIN", i)).ToDictionary(r => r.Key);
        var changes = rows.Keys.Select(k => new RowChange(ChangeKind.Insert, k, "x")).ToList();

        var batches = BatchBuilder.Build(Inventory, changes, rows, revision: 7, batchSize: 2);

        Assert.Equal(new[] { 2, 2, 1 }, batches.Select(b => b.Changes.Count));
        Assert.All(batches, b => Assert.Equal(7, b.Revision));
    }

    // --- Revision numbers ---

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"erp-sync-test-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Revision_always_goes_up_even_after_a_restart()
    {
        var first = await new SqliteFingerprintStore(_path).NextRevisionAsync(default);
        var second = await new SqliteFingerprintStore(_path).NextRevisionAsync(default);

        Assert.True(second > first);
    }

    [Fact]
    public async Task Fresh_state_file_still_starts_above_older_revisions()
    {
        var before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var revision = await new SqliteFingerprintStore(_path).NextRevisionAsync(default);

        Assert.True(revision >= before);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); // let go of the file so it can be deleted
        File.Delete(_path);
    }

    // --- IngestClient against a fake API ---

    /// <summary>Stands in for the network: records the request and returns a canned answer.</summary>
    private sealed class FakeApi(HttpStatusCode status, string body) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpRequestMessage? Request { get; private set; }
        public byte[] RequestBody { get; private set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            RequestBody = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }

        public HttpClient CreateClient(string name) => new(this) { BaseAddress = new Uri("http://api.test/") };
    }

    private static PushBatch SampleBatch() =>
        BatchBuilder.Build(Inventory, [new RowChange(ChangeKind.Insert, "A100|MAIN", "x")],
            new Dictionary<string, ErpRow> { ["A100|MAIN"] = Row("A100", "MAIN", 12) }, 7, 500)[0];

    [Fact]
    public async Task Push_is_signed_so_the_API_would_accept_it()
    {
        var api = new FakeApi(HttpStatusCode.OK, """{"applied":1,"skipped":0}""");
        var client = new IngestClient(api, new SigningSecret(Secret), TimeProvider.System);

        var result = await client.PushAsync(SampleBatch(), default);

        Assert.Equal(new PushResult(1, 0), result);
        Assert.Equal("http://api.test/api/ingest", api.Request!.RequestUri!.ToString());
        var timestamp = long.Parse(api.Request.Headers.GetValues(RequestSigner.TimestampHeader).Single());
        var signature = api.Request.Headers.GetValues(RequestSigner.SignatureHeader).Single();
        Assert.True(RequestSigner.Verify(Secret, timestamp, api.RequestBody, signature));
    }

    [Fact]
    public async Task Failed_push_throws_so_fingerprints_are_not_saved()
    {
        var api = new FakeApi(HttpStatusCode.InternalServerError, "boom");
        var client = new IngestClient(api, new SigningSecret(Secret), TimeProvider.System);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.PushAsync(SampleBatch(), default));
        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
    }
}
