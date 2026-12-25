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

// Separate read-only endpoints; never call the posting function from here.
public static class ReceiptDocumentEndpoints
{
    private static bool Allowed(HttpContext http, IConfiguration config, bool development, out string cs)
    {
        cs = config.GetConnectionString("NeoLaw") ?? "";
        var expected = config["PosPosting:TestDatabase"];
        if (!development || !config.GetValue<bool>("PosPosting:Enabled") ||
            http.Connection.RemoteIpAddress is not IPAddress ip || !IPAddress.IsLoopback(ip) ||
            string.IsNullOrWhiteSpace(expected) || !expected.EndsWith("_test", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(cs)) return false;
        try { return new NpgsqlConnectionStringBuilder(cs).Database == expected; }
        catch (ArgumentException) { return false; }
    }
    public static void MapNeoLawReceiptDocuments(this WebApplication app)
    {
        bool development = app.Environment.IsDevelopment();
        app.MapGet("/pos/receipt-documents/{number:long}", async (long number, HttpContext http, IConfiguration config, ILoggerFactory logs, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Allowed(http,config,development,out var cs)) return Results.StatusCode(403);
            if (number <= 0) return Results.BadRequest();
            try
            {
                await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand("SELECT neolaw.pos_receipt_document_v1(@number)::text",db) { CommandTimeout=5 };
                cmd.Parameters.AddWithValue("number",number);
                var json = await cmd.ExecuteScalarAsync(ct) as string;
                return json is null ? Results.NotFound() : Results.Content(json,"application/json");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception ex) { logs.CreateLogger("NeoLaw.ReceiptDocuments").LogWarning("Receipt read failed: {Kind}",ex.GetType().Name); return Results.StatusCode(503); }
        });
        app.MapGet("/pos/receipt-documents", async (string? q, long? before, HttpContext http, IConfiguration config, ILoggerFactory logs, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Allowed(http,config,development,out var cs)) return Results.StatusCode(403);
            if ((q?.Length ?? 0)>200 || before is <=0) return Results.BadRequest();
            try
            {
                await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand("SELECT neolaw.pos_receipt_history_v1(@q,@before)::text",db) { CommandTimeout=5 };
                cmd.Parameters.AddWithValue("q",q ?? "");
                cmd.Parameters.AddWithValue("before",NpgsqlDbType.Bigint,(object?)before ?? DBNull.Value);
                var json = await cmd.ExecuteScalarAsync(ct) as string;
                return json is null ? Results.StatusCode(503) : Results.Content(json,"application/json");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception ex) { logs.CreateLogger("NeoLaw.ReceiptDocuments").LogWarning("Receipt history failed: {Kind}",ex.GetType().Name); return Results.StatusCode(503); }
        });
    }
}
