using ErpSync.Shared;

namespace ErpSync.Api.Security;

/// <summary>
/// Runs before every /api endpoint. Lets the request through only if it carries a valid signature
/// with a recent timestamp; otherwise answers 401 Unauthorized and the endpoint never runs.
/// </summary>
public sealed class SignatureVerificationMiddleware(
    RequestDelegate next,
    string secret,
    TimeProvider clock,
    ILogger<SignatureVerificationMiddleware> logger)
{
    // How far the bridge's clock and the API's clock may disagree, and how long a captured
    // request stays usable. Five minutes is a common choice.
    private const int MaxAgeSeconds = 300;

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;

        if (!long.TryParse(request.Headers[RequestSigner.TimestampHeader], out var timestamp)
            || string.IsNullOrEmpty(request.Headers[RequestSigner.SignatureHeader]))
        {
            await RejectAsync(context, "Missing signature headers.");
            return;
        }

        var ageSeconds = Math.Abs(clock.GetUtcNow().ToUnixTimeSeconds() - timestamp);
        if (ageSeconds > MaxAgeSeconds)
        {
            await RejectAsync(context, "Timestamp is too old or too far in the future.");
            return;
        }

        // Read the raw body bytes to check them. Normally the body can only be read once, and the endpoint
        // still needs it to build the IngestBatch. EnableBuffering keeps a copy so we can rewind to the start.
        request.EnableBuffering();
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, context.RequestAborted);
        request.Body.Position = 0;

        if (!RequestSigner.Verify(secret, timestamp, buffer.ToArray(), request.Headers[RequestSigner.SignatureHeader].ToString()))
        {
            await RejectAsync(context, "Signature does not match.");
            return;
        }

        await next(context);
    }

    private async Task RejectAsync(HttpContext context, string reason)
    {
        logger.LogWarning("Rejected {Method} {Path} from {Ip}: {Reason}",
            context.Request.Method, context.Request.Path, context.Connection.RemoteIpAddress, reason);

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsync(reason);
    }
}
