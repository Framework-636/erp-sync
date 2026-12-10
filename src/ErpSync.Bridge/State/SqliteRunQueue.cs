using System.Text.Json;
using ErpSync.Bridge.Pushing;
using Microsoft.Data.Sqlite;

namespace ErpSync.Bridge.State;

/// <summary>
/// Run reports waiting to be sent to the API, kept in bridge-state.db.
/// Every report goes in here first and is only removed once the API has it. So the reports for
/// failed cycles while the API was down (the most interesting ones) still arrive once it's back,
/// even if the bridge was restarted in between.
/// </summary>
public sealed class SqliteRunQueue
{
    private readonly string _connectionString;

    public SqliteRunQueue(string filePath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = filePath }.ToString();

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        // AUTOINCREMENT numbers rows 1, 2, 3... so "ORDER BY Id" is the order they were added.
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS PendingRun (
                Id     INTEGER PRIMARY KEY AUTOINCREMENT,
                Report TEXT    NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    public async Task EnqueueAsync(SyncRunReport report, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO PendingRun (Report) VALUES ($report)";
        // Stored as JSON text: simple, and the report can grow new fields without a schema change.
        command.Parameters.AddWithValue("$report", JsonSerializer.Serialize(report, JsonSerializerOptions.Web));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>The oldest reports still waiting, at most <paramref name="max"/>.</summary>
    public async Task<List<(long Id, SyncRunReport Report)>> LoadAsync(int max, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Report FROM PendingRun ORDER BY Id LIMIT $max";
        command.Parameters.AddWithValue("$max", max);

        var pending = new List<(long, SyncRunReport)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var report = JsonSerializer.Deserialize<SyncRunReport>(reader.GetString(1), JsonSerializerOptions.Web)!;
            pending.Add((reader.GetInt64(0), report));
        }

        return pending;
    }

    /// <summary>Removes reports the API has confirmed.</summary>
    public async Task DeleteAsync(IReadOnlyList<long> ids, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM PendingRun WHERE Id = $id";
        var id = command.Parameters.Add("$id", SqliteType.Integer);

        foreach (var value in ids)
        {
            id.Value = value;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
