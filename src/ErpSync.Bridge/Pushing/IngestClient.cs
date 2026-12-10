using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ErpSync.Shared;

namespace ErpSync.Bridge.Pushing;

/// <summary>The shared secret for signing requests, as its own type so dependency injection can hand it out.</summary>
public sealed record SigningSecret(string Value);

/// <summary>
/// Talks to the API: sends batches of changes and run reports, signed.
/// Throws if the API doesn't answer with success, so the caller knows not to save anything.
/// </summary>
public sealed class IngestClient(IHttpClientFactory httpClientFactory, SigningSecret secret, TimeProvider clock)
{
    public const string HttpClientName = "ErpSyncApi";

    public Task<PushResult> PushAsync(PushBatch batch, CancellationToken cancellationToken) =>
        PostSignedAsync<PushBatch, PushResult>("api/ingest", batch, $"{batch.Table} revision {batch.Revision}", cancellationToken);

    /// <summary>Sends run reports; returns how many the API saved (it skips ones it already has).</summary>
    public async Task<int> ReportRunsAsync(IReadOnlyList<SyncRunReport> runs, CancellationToken cancellationToken)
    {
        var result = await PostSignedAsync<IReadOnlyList<SyncRunReport>, RunReportResult>(
            "api/sync-runs", runs, $"{runs.Count} run report(s)", cancellationToken);
        return result.Saved;
    }

    // The shared part of every call: serialize once, sign those exact bytes, send, check the answer.
    private async Task<TResult> PostSignedAsync<TPayload, TResult>(
        string path, TPayload payload, string description, CancellationToken cancellationToken)
    {
        // Serialize once, to bytes. The exact same bytes are signed and sent:
        // if they differed by even a space, the API's signature check would fail.
        var body = JsonSerializer.SerializeToUtf8Bytes(payload, JsonSerializerOptions.Web);
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds();

        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
        request.Headers.Add(RequestSigner.TimestampHeader, timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(RequestSigner.SignatureHeader, RequestSigner.Sign(secret.Value, timestamp, body));

        // CreateClient gives a client with the base address and retry handler set up in Program.cs.
        var http = httpClientFactory.CreateClient(HttpClientName);
        using var response = await http.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"API answered {(int)response.StatusCode} {response.StatusCode} to {description}: {detail}",
                null,
                response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<TResult>(JsonSerializerOptions.Web, cancellationToken)
            ?? throw new HttpRequestException("API answered with an empty body.");
    }
}
