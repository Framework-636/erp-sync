using System.Text.Json;

namespace ErpSync.Api.Ingest;

/// <summary>
/// Reads one change's column values with the right C# type, and turns any missing or
/// wrongly typed value into an IngestException that names the column.
/// Column names are matched ignoring case, like SQL Server does.
/// </summary>
public sealed class RowValues(IReadOnlyDictionary<string, JsonElement> values)
{
    private readonly Dictionary<string, JsonElement> _values = new(values, StringComparer.OrdinalIgnoreCase);

    public string String(string column) =>
        NullableString(column) ?? throw new IngestException($"Column '{column}' can't be null.");

    public string? NullableString(string column) => Read(column, e => e.GetString());

    public int Int(string column) => Read(column, e => e.GetInt32());

    public decimal Decimal(string column) => Read(column, e => e.GetDecimal());

    public decimal? NullableDecimal(string column) => Read(column, e => (decimal?)e.GetDecimal());

    public bool Bool(string column) => Read(column, e => e.GetBoolean());

    private T Read<T>(string column, Func<JsonElement, T> convert)
    {
        if (!_values.TryGetValue(column, out var element))
        {
            throw new IngestException($"Column '{column}' is missing.");
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            // default(T) is null for string? and decimal?. For int, decimal and bool it would be 0 or false,
            // which would silently save a wrong value, so those refuse a null instead.
            return default(T) is null
                ? default!
                : throw new IngestException($"Column '{column}' can't be null.");
        }

        try
        {
            return convert(element);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            // GetInt32 on "abc", GetBoolean on 5, and so on.
            throw new IngestException($"Column '{column}' has the wrong type: {element}.");
        }
    }
}
