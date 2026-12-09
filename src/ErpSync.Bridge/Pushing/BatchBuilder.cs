using ErpSync.Bridge.Detection;
using ErpSync.Bridge.Reading;

namespace ErpSync.Bridge.Pushing;

/// <summary>
/// Turns one table's detected changes into the batches the API expects.
/// A plain function with no I/O, so it's easy to test.
/// </summary>
public static class BatchBuilder
{
    public static IReadOnlyList<PushBatch> Build(
        TableDefinition table,
        IReadOnlyList<RowChange> changes,
        IReadOnlyDictionary<string, ErpRow> rowsByKey,
        long revision,
        int batchSize)
    {
        var pushChanges = changes.Select(change => new PushChange(
            change.Kind.ToString(),
            SplitKey(table, change.Key),
            // A deleted row is gone from the ERP, so there are no values to send, only its key.
            change.Kind == ChangeKind.Delete ? null : rowsByKey[change.Key].Values));

        // Chunk splits the list into pieces of at most batchSize. Every piece keeps the same revision:
        // they're all part of the same cycle.
        return pushChanges
            .Chunk(batchSize)
            .Select(chunk => new PushBatch(table.Name, revision, chunk))
            .ToList();
    }

    /// <summary>
    /// "A100|MAIN" + key columns [ItemCode, WarehouseCode] => { ItemCode: A100, WarehouseCode: MAIN }.
    /// The reverse of how SqlServerErpReader builds keys.
    /// </summary>
    public static Dictionary<string, string> SplitKey(TableDefinition table, string key)
    {
        var parts = key.Split('|');
        if (parts.Length != table.KeyColumns.Length)
        {
            // Would happen if a key value itself contained "|". Fail loudly rather than send a wrong key.
            throw new InvalidOperationException(
                $"Key '{key}' of {table.Name} has {parts.Length} parts but the table has {table.KeyColumns.Length} key columns.");
        }

        return table.KeyColumns.Zip(parts).ToDictionary(pair => pair.First, pair => pair.Second);
    }
}
