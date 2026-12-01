namespace ErpSync.Bridge.Reading;

public sealed class TableDefinition
{
    public string Schema { get; init; } = "dbo";
    public string Name { get; init; } = "";
    public string[] KeyColumns { get; init; } = [];
    public string[] Columns { get; init; } = [];
}