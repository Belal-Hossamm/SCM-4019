using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.ConfigureEndpointDefaults(e => e.Protocols = HttpProtocols.Http2));
builder.WebHost.UseUrls(builder.Configuration["BIND"] ?? "http://127.0.0.1:5419");
builder.Services.AddGrpc();
builder.Services.AddSingleton<Ledger>();
var app = builder.Build();
app.MapGrpcService<CreditService>();
app.Run();
