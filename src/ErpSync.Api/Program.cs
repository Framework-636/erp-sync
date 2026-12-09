using ErpSync.Api.Data;
using ErpSync.Api.Ingest;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var cloudConnectionString = builder.Configuration.GetConnectionString("Cloud")
    ?? throw new InvalidOperationException(
        "Connection string 'Cloud' is missing. Set it with dotnet user-secrets (see README).");

// Register the DbContext so endpoints can ask for a CloudDbContext and get one per request.
builder.Services.AddDbContext<CloudDbContext>(options => options.UseSqlServer(cloudConnectionString));

// One ingester per synced table. "Scoped" = a new one per request, sharing that request's DbContext.
builder.Services.AddScoped<ITableIngester, ItemIngester>();
builder.Services.AddScoped<ITableIngester, ItemWarehouseIngester>();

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

app.Run();
