using ErpSync.Bridge;
using ErpSync.Bridge.Reading;
using ErpSync.Bridge.State;

var builder = Host.CreateApplicationBuilder(args);

var erpConnectionString = builder.Configuration.GetConnectionString("ErpStandIn")
    ?? throw new InvalidOperationException(
        "Connection string 'ErpStandIn' is missing. Set it with dotnet user-secrets (see README).");

// Read the "Bridge" section of appsettings.json into BridgeOptions, and refuse to start
// if it's missing or a table has no key or no columns.
builder.Services.AddOptions<BridgeOptions>()
    .Bind(builder.Configuration.GetSection(BridgeOptions.SectionName))
    .Validate(o => o.Tables.Count > 0, "Bridge:Tables is empty. Add at least one table to appsettings.json.")
    .Validate(o => o.Tables.All(t => t.Name != "" && t.KeyColumns.Length > 0 && t.Columns.Length > 0),
        "Every table in Bridge:Tables needs a Name, at least one KeyColumn, and at least one Column.")
    .Validate(o => o.IntervalSeconds >= 1, "Bridge:IntervalSeconds must be at least 1.")
    .ValidateOnStart();

builder.Services.AddSingleton<IErpReader>(new SqlServerErpReader(erpConnectionString));

// The fingerprint file lives next to the Bridge project, wherever you run it from.
var statePath = Path.Combine(
    builder.Environment.ContentRootPath,
    builder.Configuration[$"{BridgeOptions.SectionName}:StatePath"] ?? "bridge-state.db");
builder.Services.AddSingleton<IFingerprintStore>(new SqliteFingerprintStore(statePath));

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
