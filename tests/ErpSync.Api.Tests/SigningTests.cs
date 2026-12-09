using System.Text;
using ErpSync.Api.Security;
using ErpSync.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace ErpSync.Api.Tests;

public class SigningTests
{
    private const string Secret = "test-secret-that-is-at-least-32-characters-long";
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("""{"table":"Item","revision":1,"changes":[]}""");
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    // --- RequestSigner on its own ---

    [Fact]
    public void Signature_verifies_with_the_same_secret_timestamp_and_body()
    {
        var signature = RequestSigner.Sign(Secret, 1000, Body);

        Assert.True(RequestSigner.Verify(Secret, 1000, Body, signature));
    }

    [Fact]
    public void Changing_one_byte_of_the_body_breaks_the_signature()
    {
        var signature = RequestSigner.Sign(Secret, 1000, Body);
        var tampered = (byte[])Body.Clone();
        tampered[^3] ^= 1; // flip one bit near the end

        Assert.False(RequestSigner.Verify(Secret, 1000, tampered, signature));
    }

    [Fact]
    public void A_different_timestamp_or_secret_breaks_the_signature()
    {
        var signature = RequestSigner.Sign(Secret, 1000, Body);

        Assert.False(RequestSigner.Verify(Secret, 1001, Body, signature));
        Assert.False(RequestSigner.Verify(Secret + "x", 1000, Body, signature));
    }

    [Fact]
    public void Garbage_signature_is_rejected_not_an_error()
    {
        Assert.False(RequestSigner.Verify(Secret, 1000, Body, "not-hex!"));
    }

    // --- The middleware in front of /api ---

    private static async Task<(int Status, bool ReachedEndpoint, string BodySeenByEndpoint)> SendAsync(
        byte[] body, long? timestamp, string? signature)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/api/ingest";
        context.Request.Body = new MemoryStream(body);
        if (timestamp is not null) context.Request.Headers[RequestSigner.TimestampHeader] = timestamp.ToString();
        if (signature is not null) context.Request.Headers[RequestSigner.SignatureHeader] = signature;

        var reached = false;
        var seen = "";
        var middleware = new SignatureVerificationMiddleware(
            async ctx =>
            {
                // Stands in for the endpoint: proves the body can still be read after the check.
                reached = true;
                seen = await new StreamReader(ctx.Request.Body).ReadToEndAsync();
            },
            Secret,
            TimeProvider.System,
            NullLogger<SignatureVerificationMiddleware>.Instance);

        await middleware.InvokeAsync(context);
        return (context.Response.StatusCode, reached, seen);
    }

    [Fact]
    public async Task Signed_request_reaches_the_endpoint_with_its_body_intact()
    {
        var now = Now;
        var (status, reached, seen) = await SendAsync(Body, now, RequestSigner.Sign(Secret, now, Body));

        Assert.Equal(200, status);
        Assert.True(reached);
        Assert.Equal(Encoding.UTF8.GetString(Body), seen);
    }

    [Fact]
    public async Task Unsigned_request_is_rejected()
    {
        var (status, reached, _) = await SendAsync(Body, null, null);

        Assert.Equal(401, status);
        Assert.False(reached);
    }

    [Fact]
    public async Task Tampered_request_is_rejected()
    {
        var now = Now;
        var signature = RequestSigner.Sign(Secret, now, Body);
        var tampered = Encoding.UTF8.GetBytes("""{"table":"Item","revision":999,"changes":[]}""");

        var (status, reached, _) = await SendAsync(tampered, now, signature);

        Assert.Equal(401, status);
        Assert.False(reached);
    }

    [Fact]
    public async Task Old_request_is_rejected_even_with_a_valid_signature()
    {
        var tenMinutesAgo = Now - 600;
        var (status, reached, _) = await SendAsync(Body, tenMinutesAgo, RequestSigner.Sign(Secret, tenMinutesAgo, Body));

        Assert.Equal(401, status);
        Assert.False(reached);
    }
}
