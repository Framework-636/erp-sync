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
    private readonly TimeProvider _clock;

    public SqliteFingerprintStore(string filePath, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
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

            -- Small name/value table for anything else the bridge must remember (#38: the last revision).
            CREATE TABLE IF NOT EXISTS Meta (
                Name  TEXT    NOT NULL PRIMARY KEY,
                Value INTEGER NOT NULL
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

    public async Task<long> NextRevisionAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        await using var read = connection.CreateCommand();
        read.CommandText = "SELECT Value FROM Meta WHERE Name = 'LastRevision'";
        var last = (long?)await read.ExecuteScalarAsync(cancellationToken) ?? 0;

        // Whichever is bigger: one more than last time, or the current time in milliseconds.
        // "last + 1" guarantees it always goes up, even if the PC clock is moved backwards.
        // "now in ms" guarantees a fresh start (bridge-state.db deleted, new PC) still lands above
        // every revision the API already has, so the API's "only if newer" rule doesn't skip everything.
        var next = Math.Max(last + 1, _clock.GetUtcNow().ToUnixTimeMilliseconds());

        await using var write = connection.CreateCommand();
        write.CommandText = """
            INSERT INTO Meta (Name, Value) VALUES ('LastRevision', $value)
            ON CONFLICT (Name) DO UPDATE SET Value = excluded.Value
            """;
        write.Parameters.AddWithValue("$value", next);
        await write.ExecuteNonQueryAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return next;
    }
}
