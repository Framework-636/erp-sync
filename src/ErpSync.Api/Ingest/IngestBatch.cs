using System.Text.Json;
using System.Text.Json.Serialization;

namespace ErpSync.Api.Ingest;

/// <summary>
/// What the bridge sends: every change it found in one table in one cycle.
/// All changes in a batch share the cycle's revision number.
/// </summary>
public sealed record IngestBatch(string Table, long Revision, IReadOnlyList<IngestChange> Changes);

/// <summary>
/// One changed row. Key holds the key columns by name, e.g. { "ItemCode": "A100", "WarehouseCode": "MAIN" }.
/// Values holds every bridged column (key columns included) for an insert or update, and is null for a delete.
/// Values are JsonElement ("some JSON value, not converted yet"), because each column has its own type;
/// RowValues turns them into strings, decimals, etc. once we know which column is which.
/// </summary>
public sealed record IngestChange(
    IngestKind Kind,
    Dictionary<string, string> Key,
    Dictionary<string, JsonElement>? Values);

// Sent as text ("Insert") rather than a number (0), so the JSON reads clearly.
[JsonConverter(typeof(JsonStringEnumConverter<IngestKind>))]
public enum IngestKind
{
    Insert,
    Update,
    Delete,
}

/// <summary>What the API answers: how many changes it saved, and how many it skipped.</summary>
public sealed record IngestResult(int Applied, int Skipped);
