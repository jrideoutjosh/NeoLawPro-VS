using System;
using System.Collections.Generic;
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

// DEVELOPMENT ONLY. Workstation owner is not an authenticated staff identity.
public static class ReceiptEndpoints
{
    public sealed record PostRequest(Guid Key, string Owner, JsonElement ExpectedSnapshot);

    private static bool Allowed(
        HttpContext http,
        IConfiguration config,
        bool development,
        out string cs)
    {
        cs = config.GetConnectionString("NeoLaw") ?? "";

        bool enabled =
            config.GetValue<bool>("PosPosting:Enabled");

        string? expected =
            config["PosPosting:TestDatabase"];

        IPAddress? ip =
            http.Connection.RemoteIpAddress;

        bool loopback =
            ip is not null && IPAddress.IsLoopback(ip);

        string? actual = null;

        if (!string.IsNullOrWhiteSpace(cs))
        {
            try
            {
                actual =
                    new NpgsqlConnectionStringBuilder(cs).Database;
            }
            catch (ArgumentException)
            {
                System.Diagnostics.Debug.WriteLine(
                    "[POS Posting] Invalid connection string.");

                return false;
            }
        }

        bool testSuffix =
            !string.IsNullOrWhiteSpace(expected) &&
            expected.EndsWith(
                "_test",
                StringComparison.OrdinalIgnoreCase);

        bool databaseMatches =
            string.Equals(
                actual,
                expected,
                StringComparison.Ordinal);

        System.Diagnostics.Debug.WriteLine(
            "========== POS POSTING SAFETY CHECK ==========");

        System.Diagnostics.Debug.WriteLine(
            $"Development environment : {development}");

        System.Diagnostics.Debug.WriteLine(
            $"Posting enabled         : {enabled}");

        System.Diagnostics.Debug.WriteLine(
            $"Remote IP               : {ip}");

        System.Diagnostics.Debug.WriteLine(
            $"Loopback confirmed      : {loopback}");

        System.Diagnostics.Debug.WriteLine(
            $"Expected database       : [{expected}]");

        System.Diagnostics.Debug.WriteLine(
            $"Actual database         : [{actual}]");

        System.Diagnostics.Debug.WriteLine(
            $"Test database suffix    : {testSuffix}");

        System.Diagnostics.Debug.WriteLine(
            $"Database names match    : {databaseMatches}");

        System.Diagnostics.Debug.WriteLine(
            "==============================================");

        return development
            && enabled
            && loopback
            && !string.IsNullOrWhiteSpace(cs)
            && testSuffix
            && databaseMatches;
    }

    private static bool ValidOwner(string? owner) => !string.IsNullOrWhiteSpace(owner) && owner.Length <= 300;
    private static readonly HashSet<string> SafeMessages = new(StringComparer.Ordinal)
    {
        "Draft not found in this recovery scope.", "Draft changed; reload before posting.",
        "Draft is not open or uses an unsupported snapshot version.", "Unsupported or incomplete receipt draft.",
        "Enter a valid payment amount in dollars and cents.", "Enter a positive payment amount within the supported limit.",
        "Complete the visible payment instrument or restore the preceding instrument.", "Invalid earlier payment instrument.",
        "Select a supported payment method.", "Enter a payment reference for every non-cash instrument.",
        "Complete the payer name and verify the payment reference length.", "Invalid earlier allocation or client mismatch.",
        "No funds remain for the final allocation. Adjust the earlier allocations or payments.",
        "Select a valid matter or clear the matter field.", "Select an active attorney for every allocation.",
        "Invalid matter identifier.", "Enter a valid purpose for every allocation.", "Select Trust or Operating for every allocation.",
        "Mixed Trust and Operating allocations are not enabled. Allocate mixed funds to Trust and disburse separately.",
        "Receipt total exceeds the supported limit.", "A receipt can contain at most 100 allocations and instruments.",
        "Complete the client name and shorten the memo if necessary.", "Official receipt numbering has not been configured.", "Development posting requires a test database.",
        "Client not found in directory.", "Allocation requires an active attorney.", "Matter is not associated with this client.",
        "Allocated and received totals must match."
    };
    private static IResult Failure(Exception ex, ILoggerFactory logs)
    {
        logs.CreateLogger("NeoLaw.Posting").LogWarning("Posting request failed: {Kind} / {SqlState}", ex.GetType().Name, (ex as PostgresException)?.SqlState);
        if (ex is PostgresException pg)
        {
            if (SafeMessages.Contains(pg.MessageText))
                return Results.Problem(pg.MessageText, statusCode: pg.SqlState == "55000" ? 409 : 422);
            if (pg.SqlState is "22023" or "22P02" or "22003" or "23514" or "23502")
                return Results.Problem("Receipt data is invalid. Review the draft fields, amounts and references.", statusCode: 422);
        }
        return Results.Problem("Posting outcome is not confirmed. Do not create another receipt. Check the same draft status or retry the identical request.", statusCode: 503);
    }

    public static void MapNeoLawReceipts(this WebApplication app)
    {
        bool development = app.Environment.IsDevelopment();
        app.MapPost("/pos/receipts/post", async (PostRequest request, HttpContext http, IConfiguration config, ILoggerFactory logs, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Allowed(http, config, development, out string cs)) return Results.StatusCode(403);
            if (request.Key == Guid.Empty || !ValidOwner(request.Owner) || request.ExpectedSnapshot.ValueKind != JsonValueKind.Object)
                return Results.BadRequest("A draft key, owner and expected snapshot are required.");
            string json = request.ExpectedSnapshot.GetRawText();
            if (Encoding.UTF8.GetByteCount(json)>262144) return Results.BadRequest("Snapshot exceeds 256 KiB.");
            try
            {
                await using var db = new NpgsqlConnection(cs);
                await db.OpenAsync(ct);
                await using var tx = await db.BeginTransactionAsync(ct);
                await using var cmd = new NpgsqlCommand("SELECT receipt_id,receipt_number,replayed FROM neolaw.pos_post_saved_draft_v1(@key,@owner,@expected)",db,tx) { CommandTimeout = 15 };
                cmd.Parameters.AddWithValue("key",request.Key);
                cmd.Parameters.AddWithValue("owner",request.Owner);
                cmd.Parameters.AddWithValue("expected",NpgsqlDbType.Jsonb,json);
                long id, number; bool replayed;
                await using (var rd = await cmd.ExecuteReaderAsync(ct))
                {
                    if (!await rd.ReadAsync(ct)) throw new InvalidOperationException("Missing posting result");
                    id=rd.GetInt64(0); number=rd.GetInt64(1); replayed=rd.GetBoolean(2);
                }
                await tx.CommitAsync(ct);
                return Results.Json(new { key=request.Key, receiptId=id, receiptNumber=number, replayed, status="posted", testOnly=true });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception ex) { return Failure(ex,logs); }
        });
        app.MapGet("/pos/receipts/by-draft/{key:guid}", async (Guid key, string owner, HttpContext http, IConfiguration config, ILoggerFactory logs, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Allowed(http,config,development,out string cs)) return Results.StatusCode(403);
            if (key==Guid.Empty || !ValidOwner(owner)) return Results.BadRequest("Invalid draft recovery scope.");
            try
            {
                await using var db = new NpgsqlConnection(cs);
                await db.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand("SELECT draft_status,receipt_id,receipt_number FROM neolaw.pos_receipt_status_v1(@key,@owner)",db) { CommandTimeout=5 };
                cmd.Parameters.AddWithValue("key",key); cmd.Parameters.AddWithValue("owner",owner);
                await using var rd = await cmd.ExecuteReaderAsync(ct);
                if (!await rd.ReadAsync(ct)) return Results.NotFound();
                return Results.Json(new { key, status=rd.GetString(0), receiptId=rd.IsDBNull(1)?(long?)null:rd.GetInt64(1), receiptNumber=rd.IsDBNull(2)?(long?)null:rd.GetInt64(2),testOnly=true });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception ex) { return Failure(ex,logs); }
        });
        // Independent of /health/ready: posting disabled must not interrupt draft saves.
        app.MapGet("/health/posting", async (HttpContext http, IConfiguration config, ILoggerFactory logs, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Allowed(http,config,development,out string cs))
                return Results.Json(new { schemaVersion=1,service="clio-connector",capability="receipt-posting",status="disabled",code="test_posting_not_enabled",observedAt=DateTimeOffset.UtcNow });
            using var budget=CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                await using var db=new NpgsqlConnection(cs); await db.OpenAsync(budget.Token);
                await using var cmd=new NpgsqlCommand("SELECT neolaw.pos_posting_ready_v1() AND has_function_privilege(current_user,'neolaw.pos_post_saved_draft_v1(uuid,text,jsonb)','EXECUTE') AND has_function_privilege(current_user,'neolaw.pos_receipt_status_v1(uuid,text)','EXECUTE')",db) { CommandTimeout=2 };
                bool ready=await cmd.ExecuteScalarAsync(budget.Token) is true;
                return Results.Json(new { schemaVersion=1,service="clio-connector",capability="receipt-posting",status=ready?"ready":"degraded",code=ready?"ok":"numbering_or_permission",observedAt=DateTimeOffset.UtcNow,testOnly=true },statusCode:ready?200:503);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception ex)
            {
                logs.CreateLogger("NeoLaw.Posting").LogWarning("Posting health failed: {Kind} / {SqlState}",ex.GetType().Name,(ex as PostgresException)?.SqlState);
                return Results.Json(new { schemaVersion=1,service="clio-connector",capability="receipt-posting",status="unavailable",code="probe_failed",observedAt=DateTimeOffset.UtcNow,testOnly=true },statusCode:503);
            }
        });
    }
}
