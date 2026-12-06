using ErpSync.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var cloudConnectionString = builder.Configuration.GetConnectionString("Cloud")
    ?? throw new InvalidOperationException(
        "Connection string 'Cloud' is missing. Set it with dotnet user-secrets (see README).");

// Register the DbContext so endpoints can ask for a CloudDbContext and get one per request.
builder.Services.AddDbContext<CloudDbContext>(options => options.UseSqlServer(cloudConnectionString));

// OpenAPI describes every endpoint as JSON (at /openapi/v1.json in Development).
builder.Services.AddOpenApi();

// Health checks: a standard way for Azure (M5) and humans to ask "are you up?".
// In #30 we add a database check here, so /health also proves the API can reach SQL Server.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<CloudDbContext>();
    
var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health");

app.Run();
