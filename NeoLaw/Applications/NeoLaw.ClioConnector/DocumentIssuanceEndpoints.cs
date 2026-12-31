using System;
using System.Data;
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

// Development only. Issuance is an audit operation, not a print submission.
public static class DocumentIssuanceEndpoints
{
    public sealed record IssueRequest(Guid RequestKey, string? ExpectedHash, string? PrinterName);
    public sealed record OutcomeRequest(string? Outcome, string? Detail);

    private static bool Allowed(HttpContext http, IConfiguration cfg, bool development, out string cs)
    {
        http.Response.Headers.CacheControl = "no-store";
        cs = cfg.GetConnectionString("NeoLaw") ?? "";
        var expected = cfg["PosPosting:TestDatabase"];
        if (!development || !cfg.GetValue<bool>("PosPosting:Enabled") ||
            http.Connection.RemoteIpAddress is not IPAddress ip || !IPAddress.IsLoopback(ip) ||
            expected != "neolaw_test" || string.IsNullOrWhiteSpace(cs)) return false;
        try { return new NpgsqlConnectionStringBuilder(cs).Database == expected; }
        catch (ArgumentException) { return false; }
    }

    private static bool ValidHash(string? value)
    {
        if (value is null || value.Length != 64) return false;
        foreach (char c in value) if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f')) return false;
        return true;
    }

    private static async Task<IResult> ExecuteAsync(string cs, byte[] digest, string sql,
        Action<NpgsqlParameterCollection> bind, ILoggerFactory logs, CancellationToken ct)
    {
        try
        {
            await using var db = new NpgsqlConnection(cs);
            await db.OpenAsync(ct);
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var cmd = new NpgsqlCommand(sql, db, tx) { CommandTimeout = 20 };
            cmd.Parameters.AddWithValue("digest", NpgsqlDbType.Bytea, digest);
            bind(cmd.Parameters);
            var result = await cmd.ExecuteScalarAsync(ct);
            if (result is not string && result is not DBNull && result is not null)
                throw new InvalidOperationException("Unexpected document response type.");
            await tx.CommitAsync(ct);
            return result is string json ? Results.Content(json, "application/json") : Results.NotFound();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
        catch (PostgresException ex) when (ex.SqlState == "28000" && ex.MessageText == "Deposit session invalid.")
        { return Results.Unauthorized(); }
        catch (PostgresException ex) when (ex.SqlState == "42501" && ex.MessageText is "Deposit authorization denied." or "Document authorization denied.")
        { return Results.StatusCode(403); }
        catch (PostgresException ex) when (ex.SqlState == "P0002" && ex.MessageText is "Deposit group not found." or "Issuance not found.")
        { return Results.NotFound(); }
        catch (PostgresException ex) when (ex.SqlState == "22023")
        { return Results.Problem("Invalid document request.", statusCode: 422); }
        catch (PostgresException ex) when (ex.SqlState == "55000" && ex.MessageText is "Document changed; refresh and review." or "Issuance request payload changed." or "Issuance outcome already recorded." or "Deposit snapshot unavailable.")
        { return Results.Problem(ex.MessageText, statusCode: 409); }
        catch (Exception ex)
        {
            logs.CreateLogger("NeoLaw.DocumentIssuance").LogWarning("Document operation not confirmed: {Kind} / {SqlState}", ex.GetType().Name, (ex as PostgresException)?.SqlState);
            return Results.Problem("Document operation not confirmed. Recover or retry the identical request key and payload. Do not automatically submit or repeat a print job.", statusCode: 503);
        }
    }

    public static void MapNeoLawDocumentIssuance(this WebApplication app)
    {
        bool development = app.Environment.IsDevelopment();
        app.MapGet("/pos/deposits/{id:long}/itemization/preview", async (long id, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            if (id <= 0) return Results.BadRequest();
            return await ExecuteAsync(cs, digest, "SELECT neolaw.pos_preview_deposit_itemization_v1(@digest,@id)::text",
                p => p.AddWithValue("id", id), logs, ct);
        });
        app.MapPost("/pos/deposits/{id:long}/itemization/issue", async (long id, IssueRequest request, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            if (id <= 0 || request.RequestKey == Guid.Empty || !ValidHash(request.ExpectedHash) ||
                string.IsNullOrWhiteSpace(request.PrinterName) || request.PrinterName.Length > 512 ||
                request.PrinterName.IndexOf('\0') >= 0) return Results.BadRequest("Invalid issuance request.");
            return await ExecuteAsync(cs, digest, "SELECT neolaw.pos_issue_deposit_itemization_v1(@digest,@key,@id,@hash,@printer)::text", p =>
            {
                p.AddWithValue("key", request.RequestKey); p.AddWithValue("id", id);
                p.AddWithValue("hash", request.ExpectedHash!); p.AddWithValue("printer", request.PrinterName!);
            }, logs, ct);
        });
        app.MapGet("/pos/deposits/{id:long}/binder-packet/preview", async (long id, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            if (id <= 0) return Results.BadRequest();
            return await ExecuteAsync(cs, digest, "SELECT neolaw.pos_preview_binder_packet_v1(@digest,@id)::text",
                p => p.AddWithValue("id", id), logs, ct);
        });
        app.MapPost("/pos/deposits/{id:long}/binder-packet/issue", async (long id, IssueRequest request, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            if (id <= 0 || request.RequestKey == Guid.Empty || !ValidHash(request.ExpectedHash) ||
                string.IsNullOrWhiteSpace(request.PrinterName) || request.PrinterName.Length > 512 ||
                request.PrinterName.IndexOf('\0') >= 0) return Results.BadRequest("Invalid issuance request.");
            return await ExecuteAsync(cs, digest, "SELECT neolaw.pos_issue_binder_packet_v1(@digest,@key,@id,@hash,@printer)::text", p =>
            {
                p.AddWithValue("key", request.RequestKey); p.AddWithValue("id", id);
                p.AddWithValue("hash", request.ExpectedHash!); p.AddWithValue("printer", request.PrinterName!);
            }, logs, ct);
        });
        app.MapGet("/pos/document-issuances/by-key/{key:guid}", async (Guid key, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            if (key == Guid.Empty) return Results.BadRequest();
            return await ExecuteAsync(cs, digest, "SELECT neolaw.pos_recover_document_issuance_v1(@digest,@key)::text",
                p => p.AddWithValue("key", key), logs, ct);
        });
        app.MapPost("/pos/document-issuances/by-key/{key:guid}/outcome", async (Guid key, OutcomeRequest request, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            if (key == Guid.Empty || request.Outcome is not ("submitted" or "failed" or "unknown" or "not_submitted") ||
                (request.Detail?.Length ?? 0) > 1000 || (request.Detail?.IndexOf('\0') ?? -1) >= 0)
                return Results.BadRequest("Invalid outcome request.");
            return await ExecuteAsync(cs, digest, "SELECT neolaw.pos_record_document_outcome_v1(@digest,@key,@outcome,@detail)::text", p =>
            {
                p.AddWithValue("key", key); p.AddWithValue("outcome", request.Outcome!);
                p.AddWithValue("detail", request.Detail ?? "");
            }, logs, ct);
        });
    }
}
