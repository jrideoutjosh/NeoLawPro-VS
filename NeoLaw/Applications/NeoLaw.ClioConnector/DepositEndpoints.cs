using System;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

// Test-only preparation. This does not post a deposit, settle a card, or change a client balance.
public static class DepositEndpoints
{
    public sealed record FinalizeRequest(Guid RequestKey, string Fund, DateOnly DepositDate,
        string? Reference, string WorkstationUser, JsonElement Selection);

    private static bool Allowed(HttpContext http, IConfiguration cfg, bool development, out string cs)
    {
        http.Response.Headers.CacheControl = "no-store";
        cs = cfg.GetConnectionString("NeoLaw") ?? "";
        var expected = cfg["PosPosting:TestDatabase"];
        if (!development || !cfg.GetValue<bool>("PosPosting:Enabled") ||
            http.Connection.RemoteIpAddress is not IPAddress ip || !IPAddress.IsLoopback(ip) ||
            string.IsNullOrWhiteSpace(expected) || !expected.EndsWith("_test", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(cs)) return false;
        try { return new NpgsqlConnectionStringBuilder(cs).Database == expected; }
        catch (ArgumentException) { return false; }
    }
    private static bool ValidFund(string? fund) => fund is "Trust" or "Operating";

    private static async Task<IResult> ReadAsync(string cs, string sql, Action<NpgsqlParameterCollection> parameters,
        ILoggerFactory logs, CancellationToken ct)
    {
        try
        {
            await using var db = new NpgsqlConnection(cs);
            await db.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand(sql, db) { CommandTimeout = 10 };
            parameters(cmd.Parameters);
            var json = await cmd.ExecuteScalarAsync(ct) as string;
            return json is null ? Results.NotFound() : Results.Content(json, "application/json");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
        catch (PostgresException ex) when (ex.SqlState == "28000" && ex.MessageText == "Deposit session invalid.") { return Results.Unauthorized(); }
        catch (PostgresException ex) when (ex.SqlState == "42501" && ex.MessageText == "Deposit authorization denied.") { return Results.StatusCode(403); }
        catch (Exception ex)
        {
            logs.CreateLogger("NeoLaw.Deposits").LogWarning("Deposit read failed: {Kind} / {SqlState}", ex.GetType().Name, (ex as PostgresException)?.SqlState);
            return Results.Problem("Deposit data unavailable.", statusCode: 503);
        }
    }

    public static void MapNeoLawDeposits(this WebApplication app)
    {
        bool development = app.Environment.IsDevelopment();
        app.MapGet("/pos/deposits/pending", async (string fund, long? afterReceipt, int? afterLine,
            HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            if (!ValidFund(fund) || (afterReceipt.HasValue != afterLine.HasValue) || afterReceipt is <= 0 || afterLine is <= 0)
                return Results.BadRequest("Specify Trust or Operating and, optionally, both cursor values.");
            return await ReadAsync(cs, "SELECT neolaw.pos_deposit_pending_attributed_v1(@fund,@r,@l)::text", p =>
            {
                p.AddWithValue("fund", fund);
                p.AddWithValue("r", afterReceipt ?? 0L);
                p.AddWithValue("l", afterLine ?? 0);
            }, logs, ct);
        });
        app.MapGet("/pos/deposits", async (long? before, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            if (before is <= 0) return Results.BadRequest();
            return await ReadAsync(cs, "SELECT neolaw.pos_deposit_history_attributed_v1(@before)::text", p =>
                p.AddWithValue("before", NpgsqlDbType.Bigint, (object?)before ?? DBNull.Value), logs, ct);
        });
        app.MapGet("/pos/deposits/{id:long}", async (long id, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            if (id <= 0) return Results.BadRequest();
            return await ReadAsync(cs, "SELECT neolaw.pos_deposit_document_attributed_v1(@id)::text", p => p.AddWithValue("id", id), logs, ct);
        });
        app.MapGet("/pos/deposits/by-key/{key:guid}", async (Guid key, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            if (key == Guid.Empty) return Results.BadRequest();
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            return await ReadAsync(cs, "SELECT neolaw.pos_deposit_by_key_authenticated_v1(@digest,@key)::text", p => { p.AddWithValue("digest", NpgsqlDbType.Bytea, digest); p.AddWithValue("key", key); }, logs, ct);
        });
        app.MapPost("/pos/deposits/finalize", async (FinalizeRequest request, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, development, out var cs)) return Results.StatusCode(403);
            if (!AuthEndpoints.OwnsDraft(http, request.WorkstationUser)) return Results.StatusCode(403);
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            if (request.RequestKey == Guid.Empty || !ValidFund(request.Fund) || request.DepositDate == default ||
                (request.Reference?.Length ?? 0) > 200 || string.IsNullOrWhiteSpace(request.WorkstationUser) || request.WorkstationUser.Length > 300 ||
                request.Selection.ValueKind != JsonValueKind.Array || request.Selection.GetArrayLength() is < 1 or > 200)
                return Results.BadRequest("Invalid deposit request.");
            var selection = request.Selection.GetRawText();
            if (Encoding.UTF8.GetByteCount(selection) > 65536) return Results.BadRequest("Selection exceeds 64 KiB.");
            try
            {
                await using var db = new NpgsqlConnection(cs);
                await db.OpenAsync(ct);
                await using var tx = await db.BeginTransactionAsync(ct);
                await using var cmd = new NpgsqlCommand("SELECT neolaw.pos_finalize_deposit_authenticated_v1(@digest,@key,@fund,@date,@ref,@owner,@selection)::text", db, tx) { CommandTimeout = 20 };
                cmd.Parameters.AddWithValue("digest", NpgsqlDbType.Bytea, digest);
                cmd.Parameters.AddWithValue("key", request.RequestKey);
                cmd.Parameters.AddWithValue("fund", request.Fund);
                cmd.Parameters.AddWithValue("date", NpgsqlDbType.Date, request.DepositDate);
                cmd.Parameters.AddWithValue("ref", request.Reference ?? "");
                cmd.Parameters.AddWithValue("owner", request.WorkstationUser);
                cmd.Parameters.AddWithValue("selection", NpgsqlDbType.Jsonb, selection);
                var json = await cmd.ExecuteScalarAsync(ct) as string ?? throw new InvalidOperationException("Missing group result");
                await tx.CommitAsync(ct);
                return Results.Content(json, "application/json");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (PostgresException ex) when (ex.SqlState is "22023" or "22P02" or "22003" or "22008")
            { return Results.Problem("Invalid selection, identifier or deposit date.", statusCode: 422); }
            catch (PostgresException ex) when (ex.SqlState is "55000" or "23505")
            { return Results.Problem("Deposit request conflicts with an existing group or an ineligible instrument. Check this request key and refresh the list before proceeding.", statusCode: 409); }
            catch (PostgresException ex) when (ex.SqlState == "28000" && ex.MessageText == "Deposit session invalid.") { return Results.Unauthorized(); }
            catch (PostgresException ex) when (ex.SqlState == "42501" && ex.MessageText == "Deposit authorization denied.") { return Results.StatusCode(403); }
            catch (Exception ex)
            {
                logs.CreateLogger("NeoLaw.Deposits").LogWarning("Deposit finalization not confirmed: {Kind} / {SqlState}", ex.GetType().Name, (ex as PostgresException)?.SqlState);
                return Results.Problem("Deposit preparation not confirmed. Look up or retry the same request key; do not create a new group blindly.", statusCode: 503);
            }
        });
    }
}
