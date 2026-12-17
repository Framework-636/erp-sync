using ErpSync.Api.Dashboard;
using ErpSync.Api.Data;
using ErpSync.Api.Ingest;
using ErpSync.Api.Runs;
using ErpSync.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The shared secret the bridge signs requests with. Same value in the bridge's user secrets.
var signingSecret = builder.Configuration["Signing:Secret"] ?? "";
if (signingSecret.Length < 32)
{
    throw new InvalidOperationException(
        "Signing:Secret is missing or shorter than 32 characters. Set it with dotnet user-secrets (see README).");
}

var cloudConnectionString = builder.Configuration.GetConnectionString("Cloud")
    ?? throw new InvalidOperationException(
        "Connection string 'Cloud' is missing. Set it with dotnet user-secrets (see README).");

// Register the DbContext so endpoints can ask for a CloudDbContext and get one per request.
// EnableRetryOnFailure: if Azure SQL drops a connection for a moment (failover, maintenance),
// EF Core waits briefly and tries the same command again instead of failing the request.
builder.Services.AddDbContext<CloudDbContext>(options =>
    options.UseSqlServer(cloudConnectionString, sqlServer => sqlServer.EnableRetryOnFailure()));

// One ingester per synced table. "Scoped" = a new one per request, sharing that request's DbContext.
builder.Services.AddScoped<ITableIngester, ItemIngester>();
builder.Services.AddScoped<ITableIngester, ItemWarehouseIngester>();
builder.Services.AddScoped<SyncRunRecorder>();
builder.Services.AddScoped<DashboardQueries>();

// CORS: which other web addresses may call this API from a browser (M5 #63).
// The dashboard runs at a different address (Azure Static Web Apps), so the browser asks
// the API "may this page read your answers?" and only lets the page see them if the API says yes.
// The list comes from config: Cors:AllowedOrigins (in Azure: Cors__AllowedOrigins__0, __1, ...).
// Locally it's empty: Vite's proxy makes the dashboard and API look like one site.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).WithMethods("GET")));

// The clock, as a service, so tests could swap in a fake one.
builder.Services.AddSingleton(TimeProvider.System);

// OpenAPI describes every endpoint as JSON (at /openapi/v1.json in Development).
builder.Services.AddOpenApi();

// Health checks: a standard way for Azure (M5) and humans to ask "are you up?".
// The database check makes /health answer Unhealthy if the API can't reach SQL Server.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<CloudDbContext>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Adds the CORS answer to responses for allowed origins. Must come before the endpoints.
app.UseCors();

// Every /api request must be signed by the bridge (#34). /health and /openapi stay open,
// because Azure and people need to reach those without the secret.
// /api/dashboard is open too: the browser can't keep a secret, and those endpoints only read (M4 #48).
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api")
        && !context.Request.Path.StartsWithSegments("/api/dashboard"),
    api => api.UseMiddleware<SignatureVerificationMiddleware>(signingSecret));

app.MapHealthChecks("/health");

// The bridge posts each table's changes here. ASP.NET Core reads the JSON body into an IngestBatch.
app.MapPost("/api/ingest", async (
    IngestBatch batch,
    [FromServices] IEnumerable<ITableIngester> ingesters,
    CancellationToken cancellationToken) =>
{
    var ingester = ingesters.FirstOrDefault(
        i => string.Equals(i.Table, batch.Table, StringComparison.OrdinalIgnoreCase));

    if (ingester is null)
    {
        return Results.BadRequest(new { error = $"Unknown table '{batch.Table}'." });
    }

    try
    {
        return Results.Ok(await ingester.ApplyAsync(batch, cancellationToken));
    }
    catch (IngestException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// The bridge reports how each table's sync went (#40), including failures it couldn't report at the time.
app.MapPost("/api/sync-runs", async (
    List<SyncRunDto> runs,
    [FromServices] SyncRunRecorder recorder,
    CancellationToken cancellationToken) =>
{
    var saved = await recorder.SaveAsync(runs, cancellationToken);
    return Results.Ok(new { saved });
});

// Read-only data for the dashboard (M4). MapGroup puts all three under /api/dashboard.
// Only GETs are mapped here, so nothing under this unsigned path can change data.
var dashboard = app.MapGroup("/api/dashboard");

dashboard.MapGet("/tables", (DashboardQueries queries, CancellationToken cancellationToken) =>
    queries.GetTableStatusAsync(cancellationToken));

// ?take=50 is optional; ASP.NET Core fills "take" from the query string, or uses the default.
dashboard.MapGet("/changes", (DashboardQueries queries, CancellationToken cancellationToken, int take = 50) =>
    queries.GetRecentChangesAsync(take, cancellationToken));

dashboard.MapGet("/failures", (DashboardQueries queries, CancellationToken cancellationToken, int take = 20) =>
    queries.GetFailuresAsync(take, cancellationToken));

app.Run();
