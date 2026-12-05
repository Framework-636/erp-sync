var builder = WebApplication.CreateBuilder(args);

// OpenAPI describes every endpoint as JSON (at /openapi/v1.json in Development).
builder.Services.AddOpenApi();

// Health checks: a standard way for Azure (M5) and humans to ask "are you up?".
// In #30 we add a database check here, so /health also proves the API can reach SQL Server.
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health");

app.Run();