using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

var mode = args.FirstOrDefault() ?? "local";
var key = Environment.GetEnvironmentVariable("JWT_KEY") ?? throw new Exception("JWT_KEY missing");
string Token(string role = "User", string issuer = "equipment-lab", string audience = "rentals",
    int minutes = 30, string? secret = null)
{
    var signing = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret ?? key)), SecurityAlgorithms.HmacSha256);
    var jwt = new JwtSecurityToken(issuer, audience, [new Claim("sub","dummy"), new Claim("role", role)],
        expires:DateTime.UtcNow.AddMinutes(minutes), signingCredentials:signing);
    return new JwtSecurityTokenHandler().WriteToken(jwt);
}
if (mode == "token") { Console.WriteLine(Token(args[1])); return; }
var user = Token();
if (mode == "watch")
{
    using var stream = await StreamClient.Connect(user);
    await stream.Subscribe(args[1]);
    while (true) Console.WriteLine(await stream.Next(3600000));
}
using var local = mode == "local" ? new LocalPair() : null;
var tests = new Checks(user, Token("Administrator"));
await tests.Ready();
if (mode == "exercise") { await tests.Exercise(); return; }
await tests.Security(["", "bad.token", Token(minutes:-1), Token(secret:key+"wrong"),
    Token(issuer:"wrong"), Token(audience:"wrong")]);
await tests.Scenario(local);
if (local != null) await LedgerTests.Run();
Console.WriteLine("PASS " + mode);
