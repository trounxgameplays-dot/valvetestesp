using System.Security.Cryptography;
using System.Text;
using ProjectB.Contracts;
using ProjectB.Telemetry.Api;

var token = Environment.GetEnvironmentVariable("PROJECTB_API_TOKEN");
if (string.IsNullOrWhiteSpace(token) || token.Length < 32)
    throw new InvalidOperationException("Set PROJECTB_API_TOKEN to a secret of at least 32 characters before starting the API.");

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://127.0.0.1:5098");
builder.Services.AddSingleton<SnapshotStore>();
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_048_576);

var app = builder.Build();
var expectedToken = Encoding.UTF8.GetBytes(token);

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        var header = context.Request.Headers["Authorization"].ToString();
        var supplied = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : string.Empty;
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        var valid = suppliedBytes.Length == expectedToken.Length && CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedToken);
        if (!valid)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "unauthorized" });
            return;
        }
    }
    await next();
});

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ProjectB.Telemetry.Api", contractVersion = 1 }));
app.MapGet("/api/v1/snapshot", (SnapshotStore store) =>
{
    var snapshot = store.GetCurrent();
    return snapshot is null ? Results.NoContent() : Results.Ok(snapshot);
});
app.MapPost("/api/v1/snapshot", (MatchSnapshot snapshot, SnapshotStore store) =>
{
    var errors = SnapshotValidator.Validate(snapshot);
    if (errors.Count > 0)
        return Results.ValidationProblem(errors.GroupBy(e => "snapshot").ToDictionary(g => g.Key, g => g.ToArray()));
    if (!store.TryPublish(snapshot, out var conflict)) return Results.Conflict(new { error = conflict });
    return Results.Accepted("/api/v1/snapshot", new { accepted = true, snapshot.MatchId, snapshot.Tick, players = snapshot.Players.Count });
});

app.Run();
