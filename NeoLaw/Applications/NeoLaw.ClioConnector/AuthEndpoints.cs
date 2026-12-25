using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Npgsql;

// Trusted, loopback-only test service. Does not yet protect existing POS routes.
public static partial class AuthEndpoints
{
    public sealed record LoginRequest(string? Username, string? Password, string? Workstation);
    private static readonly object HashUser = new();
    private static readonly PasswordHasher<object> Hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210000 }));
    private static readonly string DummyHash = Hasher.HashPassword(HashUser, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    private static bool Allowed(HttpContext h, IConfiguration c, bool dev, out string cs)
    {
        h.Response.Headers.CacheControl = "no-store";
        cs = c.GetConnectionString("NeoLaw") ?? "";
        if (!dev || !c.GetValue<bool>("NeoLawAuth:Enabled") || h.Connection.RemoteIpAddress is not IPAddress ip || !IPAddress.IsLoopback(ip)) return false;
        try { return new NpgsqlConnectionStringBuilder(cs).Database == "neolaw_test" && c["PosPosting:TestDatabase"] == "neolaw_test"; }
        catch (ArgumentException) { return false; }
    }
    private static byte[]? Digest(HttpContext h)
    {
        string a = h.Request.Headers.Authorization.ToString();
        if (!a.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || a.Length != 71) return null;
        try { return SHA256.HashData(Convert.FromHexString(a[7..])); }
        catch (FormatException) { return null; }
    }
    private static async Task<object?> Scalar(NpgsqlConnection db, NpgsqlTransaction? tx, string sql, CancellationToken ct, params (string Name, object Value)[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, db, tx) { CommandTimeout = 15 };
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return await cmd.ExecuteScalarAsync(ct);
    }
    private static IResult Unavailable() => Results.Problem("Authentication service unavailable. Try again.", statusCode: 503);
    public static void MapNeoLawAuth(this WebApplication app)
    {
        bool dev = app.Environment.IsDevelopment();
        app.MapGet("/auth/health", (HttpContext h, IConfiguration c) => Results.Json(new { testOnly = true, enabled = Allowed(h, c, dev, out _) }));
        app.MapPost("/auth/login", async (LoginRequest r, HttpContext h, IConfiguration c, CancellationToken ct) =>
        {
            if (!Allowed(h, c, dev, out string cs)) return Results.StatusCode(403);
            string subject = (r.Username ?? "").Trim().ToLowerInvariant();
            string workstation = (r.Workstation ?? "").Trim();
            if (!Regex.IsMatch(subject, @"\A[a-z0-9][a-z0-9._-]{0,63}\z") || workstation.Length is < 1 or > 256 || workstation.Any(char.IsControl) || r.Password is null || r.Password.Length is < 1 or > 256) return Results.Unauthorized();
            try
            {
                await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
                await using var tx = await db.BeginTransactionAsync(ct);
                var raw = await Scalar(db, tx, "SELECT neolaw_auth.login_candidate_v1(@u)::text", ct, ("u", subject));
                using var doc = JsonDocument.Parse((string)raw!); var root = doc.RootElement;
                string? status = root.GetProperty("status").GetString();
                if (status is "busy" or "throttled") { h.Response.Headers.RetryAfter = status == "busy" ? "2" : "300"; return Results.StatusCode(429); }
                bool candidate = status == "candidate";
                string hash = candidate ? root.GetProperty("passwordHash").GetString()! : DummyHash;
                bool verified;
                try { verified = Hasher.VerifyHashedPassword(HashUser, hash, r.Password) != PasswordVerificationResult.Failed; }
                catch (FormatException) { verified = false; }
                if (!candidate || !verified || !root.GetProperty("eligible").GetBoolean())
                {
                    await Scalar(db, tx, "SELECT neolaw_auth.record_login_failure_v1(@u,@w)", ct, ("u", subject), ("w", workstation));
                    await tx.CommitAsync(ct); return Results.Unauthorized();
                }
                byte[] secret = RandomNumberGenerator.GetBytes(32); byte[] digest = SHA256.HashData(secret);
                try
                {
                    await Scalar(db, tx, "SELECT neolaw_auth.issue_verified_session_v1(@i,@v,@d,@w)", ct, ("i", root.GetProperty("identityId").GetInt64()), ("v", root.GetProperty("authVersion").GetInt64()), ("d", digest), ("w", workstation));
                    var info = await Scalar(db, tx, "SELECT neolaw_auth.session_info_v1(@d)::text", ct, ("d", digest));
                    if (info is not string json) throw new InvalidOperationException("Missing session");
                    using var session = JsonDocument.Parse(json);
                    await tx.CommitAsync(ct);
                    return Results.Json(new { token = Convert.ToHexString(secret), session = session.RootElement.Clone(), testOnly = true });
                }
                finally { CryptographicOperations.ZeroMemory(secret); }
            }
            catch (PostgresException ex) when (ex.SqlState == "28000") { return Results.Unauthorized(); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception) { return Unavailable(); }
        });
        app.MapGet("/auth/session", async (HttpContext h, IConfiguration c, CancellationToken ct) =>
        {
            if (!Allowed(h, c, dev, out string cs)) return Results.StatusCode(403);
            var digest = Digest(h); if (digest is null) return Results.Unauthorized();
            try
            {
                await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
                var raw = await Scalar(db, null, "SELECT neolaw_auth.session_info_v1(@d)::text", ct, ("d", digest));
                return raw is string json ? Results.Content(json, "application/json") : Results.Unauthorized();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception) { return Unavailable(); }
        });
        app.MapPost("/auth/logout", async (HttpContext h, IConfiguration c, CancellationToken ct) =>
        {
            if (!Allowed(h, c, dev, out string cs)) return Results.StatusCode(403);
            var digest = Digest(h); if (digest is null) return Results.Unauthorized();
            try
            {
                await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
                await Scalar(db, null, "SELECT neolaw_auth.revoke_session_v1(@d)", ct, ("d", digest)); return Results.NoContent();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception) { return Unavailable(); }
        });
    }
}
