using System.Globalization;
using Microsoft.Data.SqlClient;

namespace ErpSync.Bridge.Reading;

/// <summary>
/// Reads the stand-in ERP (SQL Server). Opens a connection per read, selects only the
/// configured columns, and copies each row into an ErpRow.
/// </summary>
public sealed class SqlServerErpReader(string connectionString) : IErpReader
{
    public async Task<IReadOnlyList<ErpRow>> ReadTableAsync(TableDefinition table, CancellationToken cancellationToken)
    {
        // Key columns first, then the rest. Column i in the SELECT is columns[i] below.
        string[] columns = [.. table.KeyColumns, .. table.Columns];

        // Table and column names can't be query parameters, so each one is bracketed safely.
        var sql = $"SELECT {string.Join(", ", columns.Select(Bracket))} " +
                  $"FROM {Bracket(table.Schema)}.{Bracket(table.Name)}";

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<ErpRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var values = new Dictionary<string, object?>(columns.Length, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < columns.Length; i++)
            {
                // SQL NULL comes back as DBNull.Value; store a plain C# null instead.
                values[columns[i]] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            var key = string.Join('|', table.KeyColumns.Select(
                k => Convert.ToString(values[k], CultureInfo.InvariantCulture)));

            rows.Add(new ErpRow(key, values));
        }

        return rows;
    }

    // [Item] style quoting. A ']' inside a name is doubled, which is how SQL Server escapes it.
    private static string Bracket(string name) => $"[{name.Replace("]", "]]")}]";
}
