using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

public static class DepositEvidenceEndpoints
{
    public sealed record CashRequest(Guid RequestKey, decimal Currency, decimal Coins, string WorkstationUser);
    public sealed record AttachmentRequest(Guid RequestKey, string Filename, string MediaType, byte[] Content, string WorkstationUser);
    private static bool Allowed(HttpContext http, IConfiguration cfg, bool development, out string cs)
    {
        http.Response.Headers.CacheControl = "no-store";
        cs = cfg.GetConnectionString("NeoLaw") ?? "";
        var expected = cfg["PosPosting:TestDatabase"];
        if (!development || !cfg.GetValue<bool>("PosPosting:Enabled") || http.Connection.RemoteIpAddress is not IPAddress ip || !IPAddress.IsLoopback(ip) || string.IsNullOrWhiteSpace(expected) || !expected.EndsWith("_test", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(cs)) return false;
        try { return new NpgsqlConnectionStringBuilder(cs).Database == expected; } catch (ArgumentException) { return false; }
    }
    private static async Task<IResult> Execute(string cs, string sql, Action<NpgsqlParameterCollection> bind, bool binary, ILoggerFactory logs, CancellationToken ct)
    {
        try
        {
            await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await using var cmd = new NpgsqlCommand(sql, db, tx) { CommandTimeout = 30 }; bind(cmd.Parameters);
            var value = await cmd.ExecuteScalarAsync(ct); await tx.CommitAsync(ct);
            if (binary && value is byte[] bytes) return Results.Bytes(bytes, "application/octet-stream", fileDownloadName: "bank-acknowledgment.bin");
            if (!binary && value is string json) return Results.Content(json, "application/json");
            return Results.NotFound();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
        catch (PostgresException ex) when (ex.SqlState is "22023" or "22003") { return Results.Problem("Invalid cash count or attachment.", statusCode: 422); }
        catch (PostgresException ex) when (ex.SqlState is "55000" or "23505") { return Results.Problem("Deposit identity, existing verification or attachment limit conflicts. Refresh before retrying.", statusCode: 409); }
        catch (PostgresException ex) when (ex.SqlState == "28000" && ex.MessageText == "Deposit session invalid.") { return Results.Unauthorized(); }
        catch (PostgresException ex) when (ex.SqlState == "42501" && ex.MessageText == "Deposit authorization denied.") { return Results.StatusCode(403); }
        catch (Exception ex) { logs.CreateLogger("NeoLaw.DepositEvidence").LogWarning("Evidence operation not confirmed: {Kind} / {State}", ex.GetType().Name, (ex as PostgresException)?.SqlState); return Results.Problem("Evidence operation not confirmed. Refresh before retrying.", statusCode: 503); }
    }
    public static void MapNeoLawDepositEvidence(this WebApplication app)
    {
        var dev = app.Environment.IsDevelopment();
        app.MapGet("/pos/deposits/{id:long}/evidence", async (long id, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs)) return Results.StatusCode(403);
            return await Execute(cs, "SELECT neolaw.pos_deposit_evidence_attributed_v1(@id)::text", p => p.AddWithValue("id", id), false, logs, ct);
        });
        app.MapPost("/pos/deposits/{id:long}/cash-count", async (long id, CashRequest r, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs)) return Results.StatusCode(403);
            if (id <= 0 || r.RequestKey == Guid.Empty || string.IsNullOrWhiteSpace(r.WorkstationUser)) return Results.BadRequest();
            var digest = AuthEndpoints.ReceiptSessionDigest(http); if (digest is null) return Results.Unauthorized();
            return await Execute(cs, "SELECT neolaw.pos_verify_deposit_cash_authenticated_v1(@digest,@id,@key,@currency,@coins)::text", p => { p.AddWithValue("digest", NpgsqlDbType.Bytea, digest); p.AddWithValue("id", id); p.AddWithValue("key", r.RequestKey); p.AddWithValue("currency", r.Currency); p.AddWithValue("coins", r.Coins); }, false, logs, ct);
        });
        app.MapPost("/pos/deposits/{id:long}/acknowledgments", async (long id, AttachmentRequest r, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs)) return Results.StatusCode(403);
            if (id <= 0 || r.RequestKey == Guid.Empty || string.IsNullOrWhiteSpace(r.WorkstationUser) || string.IsNullOrWhiteSpace(r.Filename) || string.IsNullOrWhiteSpace(r.MediaType) || r.Content is null || r.Content.Length is < 1 or > 10485760) return Results.BadRequest();
            var digest = AuthEndpoints.ReceiptSessionDigest(http); if (digest is null) return Results.Unauthorized();
            return await Execute(cs, "SELECT neolaw.pos_attach_deposit_ack_authenticated_v1(@digest,@id,@key,@name,@media,@bytes)::text", p => { p.AddWithValue("digest", NpgsqlDbType.Bytea, digest); p.AddWithValue("id", id); p.AddWithValue("key", r.RequestKey); p.AddWithValue("name", r.Filename); p.AddWithValue("media", r.MediaType); p.AddWithValue("bytes", NpgsqlDbType.Bytea, r.Content); }, false, logs, ct);
        });
        app.MapGet("/pos/deposits/{id:long}/acknowledgments/{documentId:long}", async (long id, long documentId, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs)) return Results.StatusCode(403);
            return await Execute(cs, "SELECT neolaw.pos_read_deposit_ack_v1(@id,@document)", p => { p.AddWithValue("id", id); p.AddWithValue("document", documentId); }, true, logs, ct);
        });
    }
}
