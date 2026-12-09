using ErpSync.Bridge.Reading;

namespace ErpSync.Bridge;

/// <summary>
/// The "Bridge" section of appsettings.json. .NET fills this in from the JSON at startup.
/// </summary>
public sealed class BridgeOptions
{
    public const string SectionName = "Bridge";

    public List<TableDefinition> Tables { get; init; } = [];

    /// <summary>Seconds between cycles.</summary>
    public int IntervalSeconds { get; init; } = 15;

    /// <summary>The SQLite file that remembers fingerprints. Relative paths are inside the Bridge project folder.</summary>
    public string StatePath { get; init; } = "bridge-state.db";

    /// <summary>Where the API lives. Locally http://localhost:5147/; in M5, the Azure address.</summary>
    public string ApiBaseUrl { get; init; } = "";

    /// <summary>Most changes sent in one request. The first sync of ~15,000 rows goes as ~30 requests.</summary>
    public int PushBatchSize { get; init; } = 500;
}
