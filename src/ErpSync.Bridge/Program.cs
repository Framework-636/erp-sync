using ErpSync.Bridge;
using ErpSync.Bridge.Reading;

var builder = Host.CreateApplicationBuilder(args);

var erpConnectionString = builder.Configuration.GetConnectionString("ErpStandIn")
    ?? throw new InvalidOperationException(
        "Connection string 'ErpStandIn' is missing. Set it with dotnet user-secrets (see README).");

builder.Services.AddSingleton<IErpReader>(new SqlServerErpReader(erpConnectionString));
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();