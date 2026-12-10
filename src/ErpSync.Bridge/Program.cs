using ErpSync.Bridge;
using ErpSync.Bridge.Pushing;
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
    .Validate(o => Uri.TryCreate(o.ApiBaseUrl, UriKind.Absolute, out _), "Bridge:ApiBaseUrl must be a full address like http://localhost:5147/.")
    .Validate(o => o.PushBatchSize is >= 1 and <= 2000, "Bridge:PushBatchSize must be between 1 and 2000.")
    .ValidateOnStart();

builder.Services.AddSingleton<IErpReader>(new SqlServerErpReader(erpConnectionString));

// The fingerprint file lives next to the Bridge project, wherever you run it from.
var statePath = Path.Combine(
    builder.Environment.ContentRootPath,
    builder.Configuration[$"{BridgeOptions.SectionName}:StatePath"] ?? "bridge-state.db");
builder.Services.AddSingleton<IFingerprintStore>(new SqliteFingerprintStore(statePath));
builder.Services.AddSingleton(new SqliteRunQueue(statePath));

// The secret requests are signed with. Same value as the API's (see #34).
var signingSecret = builder.Configuration["Signing:Secret"] ?? "";
if (signingSecret.Length < 32)
{
    throw new InvalidOperationException(
        "Signing:Secret is missing or shorter than 32 characters. Set it with dotnet user-secrets (see README).");
}

builder.Services.AddSingleton(new SigningSecret(signingSecret));
builder.Services.AddSingleton(TimeProvider.System);

// A named HttpClient for the API. The factory hands out clients that share connections properly,
// and the standard resilience handler retries quick failures (a 503, a dropped connection) a few
// times with growing pauses before giving up on the request.
var apiBaseUrl = builder.Configuration[$"{BridgeOptions.SectionName}:ApiBaseUrl"] ?? "";
builder.Services.AddHttpClient(IngestClient.HttpClientName, client => client.BaseAddress = new Uri(apiBaseUrl))
    .AddStandardResilienceHandler();
builder.Services.AddSingleton<IngestClient>();

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
