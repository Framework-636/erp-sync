namespace ErpSync.Api.Ingest;

/// <summary>
/// The batch itself is wrong (unknown table, missing column, text where a number belongs).
/// The endpoint turns this into a 400 Bad Request, which tells the bridge "don't just resend this".
/// </summary>
public sealed class IngestException(string message) : Exception(message);
