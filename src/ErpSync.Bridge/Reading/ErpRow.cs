namespace ErpSync.Bridge.Reading;

public sealed record ErpRow(string Key, IReadOnlyDictionary<string, object?> Values);