using System;
using System.Net;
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

public static class CorrectionEndpoints
{
    public sealed record Request(Guid RequestKey, long ReceiptId, long ReceiptNumber, string Kind, int? Instrument, DateOnly EffectiveDate, string Reason, string? BankReference, string WorkstationUser, JsonElement? Allocations);
    private static bool Allowed(HttpContext http, IConfiguration cfg, bool dev, out string cs)
    {
        http.Response.Headers.CacheControl = "no-store";
        cs = cfg.GetConnectionString("NeoLaw") ?? "";
        if (!dev || !cfg.GetValue<bool>("PosPosting:Enabled") || cfg["PosPosting:TestDatabase"] != "neolaw_test" || http.Connection.RemoteIpAddress is not IPAddress ip || !IPAddress.IsLoopback(ip)) return false;
        try { return new NpgsqlConnectionStringBuilder(cs).Database == "neolaw_test"; } catch (ArgumentException) { return false; }
    }
    private static async Task<IResult> Run(string cs, string sql, Action<NpgsqlParameterCollection> bind, ILoggerFactory logs, CancellationToken ct, bool write = false)
    {
        try
        {
            await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await using var cmd = new NpgsqlCommand(sql, db, tx) { CommandTimeout = 30 }; bind(cmd.Parameters);
            var json = await cmd.ExecuteScalarAsync(ct) as string; await tx.CommitAsync(ct);
            return json is null ? Results.NotFound() : Results.Content(json, "application/json");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
        catch (PostgresException ex) when (write && ex.SqlState == "28000" && ex.MessageText == "Correction session invalid.") { return Results.Unauthorized(); }
        catch (PostgresException ex) when (write && ex.SqlState == "42501" && ex.MessageText == "Correction authorization denied.") { return Results.StatusCode(403); }
        catch (PostgresException ex) when (write && (ex.SqlState is "P0001" or "P0002" or "22023" or "22003" or "22P02" or "23514" or "23505"))
        { return Results.Problem("Correction rejected by database. Check dates, grouping, prior returns, receipt identity and allocation totals. Exact retry only; review pending request before clearing.", statusCode: 422); }
        catch (Exception ex) { logs.CreateLogger("NeoLaw.Corrections").LogWarning("Correction operation not confirmed: {Kind}/{State}", ex.GetType().Name, (ex as PostgresException)?.SqlState); return Results.Problem("Operation not confirmed. Retry only the original request.", statusCode: 503); }
    }
    public static void MapNeoLawCorrections(this WebApplication app)
    {
        bool dev = app.Environment.IsDevelopment();
        app.MapGet("/pos/corrections/receipt/{number:long}", async (long number, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs)) return Results.StatusCode(403);
            if (number <= 0) return Results.BadRequest();
            return await Run(cs, "SELECT neolaw.pos_correction_detail_attributed_v1(@number)::text", p => p.AddWithValue("number", number), logs, ct);
        });
        app.MapGet("/pos/corrections/deposit/{id:long}", async (long id, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs)) return Results.StatusCode(403);
            if (id <= 0) return Results.BadRequest();
            return await Run(cs, "SELECT neolaw.pos_deposit_correction_review_v1(@id)::text", p => p.AddWithValue("id", id), logs, ct);
        });
        app.MapGet("/pos/corrections/health", async (HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs)) return Results.StatusCode(403);
            return await Run(cs, "SELECT jsonb_build_object('testOnly',true,'enabled',@enabled AND has_function_privilege(current_user,'neolaw.pos_submit_correction_authenticated_v1(bytea,uuid,bigint,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE'))::text", p => p.AddWithValue("enabled", cfg.GetValue<bool>("PosCorrections:Enabled")), logs, ct);
        });
        app.MapPost("/pos/corrections", async (Request r, HttpContext http, IConfiguration cfg, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!Allowed(http, cfg, dev, out var cs) || !cfg.GetValue<bool>("PosCorrections:Enabled")) return Results.StatusCode(403);
            if (r.RequestKey == Guid.Empty || r.ReceiptId <= 0 || r.ReceiptNumber <= 0 || r.Kind is not ("void" or "return") || string.IsNullOrWhiteSpace(r.Reason) || r.Reason.Length > 1000 || string.IsNullOrWhiteSpace(r.WorkstationUser) || r.WorkstationUser.Length > 300 || (r.BankReference?.Length ?? 0) > 200 || r.EffectiveDate == default) return Results.BadRequest();
            if (r.Allocations is { } a && a.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null)) return Results.BadRequest();
            var digest = AuthEndpoints.ReceiptSessionDigest(http);
            if (digest is null) return Results.Unauthorized();
            return await Run(cs, "SELECT neolaw.pos_submit_correction_authenticated_v1(@digest,@key,@number,@id,@kind,@instrument,@date,@reason,@bank,@owner,@alloc)::text", p => {
                p.AddWithValue("digest", NpgsqlDbType.Bytea, digest); p.AddWithValue("key", r.RequestKey); p.AddWithValue("number", r.ReceiptNumber); p.AddWithValue("id", r.ReceiptId); p.AddWithValue("kind", r.Kind);
                p.AddWithValue("instrument", NpgsqlDbType.Integer, (object?)r.Instrument ?? DBNull.Value); p.AddWithValue("date", NpgsqlDbType.Date, r.EffectiveDate); p.AddWithValue("reason", r.Reason);
                p.AddWithValue("bank", NpgsqlDbType.Text, (object?)r.BankReference ?? DBNull.Value); p.AddWithValue("owner", r.WorkstationUser);
                p.AddWithValue("alloc", NpgsqlDbType.Jsonb, r.Allocations is { ValueKind: JsonValueKind.Object } j ? (object)j.GetRawText() : DBNull.Value);
            }, logs, ct, true);
        });
    }
}
