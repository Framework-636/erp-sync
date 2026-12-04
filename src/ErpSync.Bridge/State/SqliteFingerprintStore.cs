using ErpSync.Bridge.Detection;
using Microsoft.Data.Sqlite;

namespace ErpSync.Bridge.State;

/// <summary>
/// Keeps fingerprints in a single SQLite file on disk. SQLite is a whole database in one file,
/// with no server to run, which suits a small piece of local memory like this.
/// </summary>
public sealed class SqliteFingerprintStore : IFingerprintStore
{
    private readonly string _connectionString;

    public SqliteFingerprintStore(string filePath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = filePath }.ToString();

        // Create the table the first time. Safe to run every startup.
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Fingerprint (
                TableName   TEXT NOT NULL,
                RowKey      TEXT NOT NULL,
                Fingerprint TEXT NOT NULL,
                PRIMARY KEY (TableName, RowKey)
            );
            """;
        command.ExecuteNonQuery();
    }

    public async Task<Dictionary<string, string>> LoadAsync(string table, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT RowKey, Fingerprint FROM Fingerprint WHERE TableName = $table";
        command.Parameters.AddWithValue("$table", table);

        var fingerprints = new Dictionary<string, string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            fingerprints[reader.GetString(0)] = reader.GetString(1);
        }

        return fingerprints;
    }

    public async Task ApplyAsync(string table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Count == 0)
        {
            return;
        }

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        // One transaction: if the bridge stops halfway, none of this cycle's changes are saved,
        // so next cycle simply finds them again. Also much faster than one save per row.
        await using var transaction = connection.BeginTransaction();

        // Insert, or overwrite if the row is already there ("upsert").
        await using var upsert = connection.CreateCommand();
        upsert.CommandText = """
            INSERT INTO Fingerprint (TableName, RowKey, Fingerprint) VALUES ($table, $key, $fingerprint)
            ON CONFLICT (TableName, RowKey) DO UPDATE SET Fingerprint = excluded.Fingerprint
            """;
        var upsertTable = upsert.Parameters.Add("$table", SqliteType.Text);
        var upsertKey = upsert.Parameters.Add("$key", SqliteType.Text);
        var upsertFingerprint = upsert.Parameters.Add("$fingerprint", SqliteType.Text);

        await using var delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM Fingerprint WHERE TableName = $table AND RowKey = $key";
        var deleteTable = delete.Parameters.Add("$table", SqliteType.Text);
        var deleteKey = delete.Parameters.Add("$key", SqliteType.Text);

        foreach (var change in changes)
        {
            if (change.Kind == ChangeKind.Delete)
            {
                deleteTable.Value = table;
                deleteKey.Value = change.Key;
                await delete.ExecuteNonQueryAsync(cancellationToken);
            }
            else
            {
                upsertTable.Value = table;
                upsertKey.Value = change.Key;
                upsertFingerprint.Value = change.Fingerprint;
                await upsert.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
