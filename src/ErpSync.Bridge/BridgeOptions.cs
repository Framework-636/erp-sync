using ErpSync.Bridge.Reading;

namespace ErpSync.Bridge;

/// <summary>
/// The "Bridge" section of appsettings.json. .NET fills this in from the JSON at startup.
/// </summary>
public sealed class BridgeOptions
{
    public const string SectionName = "Bridge";

    public List<TableDefinition> Tables { get; init; } = [];
}
