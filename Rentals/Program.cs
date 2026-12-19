using System.Text;
using Equipment;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(builder.Configuration["BIND"] ?? "http://127.0.0.1:5019");
builder.WebHost.ConfigureKestrel(o => o.ConfigureEndpointDefaults(e => e.Protocols = HttpProtocols.Http1));
var key = builder.Configuration["JWT_KEY"];
if (key is null || key.Length < 32) throw new InvalidOperationException("Provide a random JWT_KEY of at least 32 characters");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.IncludeErrorDetails = false;
    o.TokenValidationParameters = new()
    {
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256], ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        ValidateIssuer = true, ValidIssuer = "equipment-lab", ValidateAudience = true,
        ValidAudience = "rentals", RoleClaimType = "role"
    };
});
builder.Services.AddAuthorization();
builder.Services.AddSingleton(new Credits.CreditsClient(GrpcChannel.ForAddress(
    builder.Configuration["CREDITS_URL"] ?? "http://127.0.0.1:5419")));
builder.Services.AddSingleton<Subscriptions>();
builder.Services.AddSingleton<RentalBook>();
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
var app = builder.Build();
app.UseWebSockets();
app.UseStatusCodePages(c => Results.Problem(statusCode:c.HttpContext.Response.StatusCode).ExecuteAsync(c.HttpContext));
app.Use(async (context, next) =>
{
    try { await next(); }
    catch (Exception ex) when (!context.Response.HasStarted)
    {
        var status = ex switch
        {
            Microsoft.AspNetCore.Http.BadHttpRequestException bad => bad.StatusCode,
            RpcException rpc => rpc.StatusCode switch
            {
                StatusCode.NotFound => 404, StatusCode.InvalidArgument => 400,
                StatusCode.ResourceExhausted or StatusCode.FailedPrecondition or StatusCode.AlreadyExists => 409,
                _ => 503
            },
            _ => 500
        };
        var detail = ex is RpcException r && status < 500 ? r.Status.Detail : null;
        await Results.Problem(statusCode:status, detail:detail).ExecuteAsync(context);
    }
});
app.UseAuthentication();
app.UseAuthorization();
var api = app.MapGroup("/rentals").RequireAuthorization();
api.MapPost("", (RentalInput input, RentalBook book) => book.Run("created", Guid.NewGuid(), input));
api.MapGet("/{id:guid}", (Guid id, RentalBook book) => book.Run("read", id));
api.MapPut("/{id:guid}", (Guid id, RentalInput input, RentalBook book) => book.Run("updated", id, input))
    .RequireAuthorization(p => p.RequireRole("Administrator"));
api.MapDelete("/{id:guid}", (Guid id, RentalBook book) => book.Run("cancelled", id))
    .RequireAuthorization(p => p.RequireRole("Administrator"));
app.MapGet("/ws", (HttpContext ctx, Subscriptions subs) => subs.Listen(ctx)).RequireAuthorization();
app.MapPost("/soap", Availability.Query);
app.MapGet("/soap", () => Results.File(Path.Combine(AppContext.BaseDirectory,"availability.wsdl"), "text/xml"));
app.MapGet("/openapi.json", () => Results.File(Path.Combine(AppContext.BaseDirectory,"openapi.json"), "application/json"));
app.MapGet("/ready", async (Credits.CreditsClient client) =>
{
    await client.GetAvailabilityAsync(new Resource { ResourceId = Rules.Load().Resources.Keys.First() },
        deadline:DateTime.UtcNow.AddSeconds(2));
    return Results.Ok();
});
app.Run();
