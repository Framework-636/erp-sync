namespace ErpSync.Bridge.Reading;

public interface IErpReader
{
    Task<IReadOnlyList<ErpRow>> ReadTableAsync(TableDefinition table, CancellationToken cancellationToken);
}