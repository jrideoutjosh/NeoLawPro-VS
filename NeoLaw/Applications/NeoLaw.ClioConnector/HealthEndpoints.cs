using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Npgsql;

// Local read-only health contract v1. Do not expose this development listener to a network.
public static class HealthEndpoints
{
    private static readonly DateTimeOffset StartedAt = new DateTimeOffset(Process.GetCurrentProcess().StartTime).ToUniversalTime();
    private static readonly string Version = typeof(HealthEndpoints).Assembly.GetName().Version?.ToString() ?? "unknown";
    private sealed record Check(string Name, string Status, long? DurationMs, string Code);

    public static void MapNeoLawHealth(this WebApplication app)
    {
        app.MapGet("/health/live", (HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Json(new { schemaVersion = 1, service = "clio-connector", status = "live",
                observedAt = DateTimeOffset.UtcNow, version = Version, uptimeSeconds = (long)Math.Max(0, (DateTimeOffset.UtcNow - StartedAt).TotalSeconds) });
        });
        app.MapGet("/health/ready", async (HttpContext http, IConfiguration config, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var elapsed = Stopwatch.StartNew();
            var checks = new List<Check>();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(3));
            var token = budget.Token;
            string? cs = config.GetConnectionString("NeoLaw");
            bool connected = false;
            if (string.IsNullOrWhiteSpace(cs)) checks.Add(new("postgresql", "unavailable", null, "not_configured"));
            else
            {
                var watch = Stopwatch.StartNew();
                try
                {
                    // Preserve the existing pool configuration; this probe is bounded by the linked token.
                    await using var db = new NpgsqlConnection(cs);
                    await db.OpenAsync(token);
                    await using (var ping = new NpgsqlCommand("SELECT 1", db) { CommandTimeout = 2 })
                        await ping.ExecuteScalarAsync(token);
                    connected = true;
                    checks.Add(new("postgresql", "ready", watch.ElapsedMilliseconds, "ok"));
                    async Task Probe(string name, string sql)
                    {
                        var timer = Stopwatch.StartNew();
                        try
                        {
                            await using var cmd = new NpgsqlCommand(sql, db) { CommandTimeout = 2 };
                            var result = await cmd.ExecuteScalarAsync(token);
                            bool ok = result is true;
                            checks.Add(new(name, ok ? "ready" : "degraded", timer.ElapsedMilliseconds, ok ? "ok" : "permission_or_schema"));
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                        catch (Exception ex) { checks.Add(new(name, "unavailable", timer.ElapsedMilliseconds, SafeCode(ex))); }
                    }
                    await Probe("directory", """
                        SELECT has_schema_privilege(current_user, 'clio_source', 'USAGE')
                           AND has_table_privilege(current_user, 'clio_source.contacts', 'SELECT')
                           AND has_table_privilege(current_user, 'clio_source.matters', 'SELECT')
                           AND has_schema_privilege(current_user, 'directory', 'USAGE')
                           AND has_table_privilege(current_user, 'directory.v_active_attorneys', 'SELECT')
                        """);
                    await Probe("draft-storage", """
                        SELECT has_schema_privilege(current_user, 'neolaw', 'USAGE')
                           AND has_table_privilege(current_user, 'neolaw.pos_receipt_drafts', 'SELECT')
                           AND has_table_privilege(current_user, 'neolaw.pos_receipt_drafts', 'INSERT')
                           AND has_table_privilege(current_user, 'neolaw.pos_receipt_drafts', 'UPDATE')
                           AND has_sequence_privilege(current_user, 'neolaw.pos_receipt_drafts_draft_number_seq', 'USAGE')
                        """);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
                catch (Exception ex)
                {
                    if (!connected) checks.Add(new("postgresql", "unavailable", watch.ElapsedMilliseconds, SafeCode(ex)));
                }
            }
            foreach (string name in new[] { "directory", "draft-storage" })
                if (!checks.Exists(c => c.Name == name)) checks.Add(new(name, "unknown", null, "dependency_unavailable"));
            bool ready = connected && checks.TrueForAll(c => c.Status == "ready");
            return Results.Json(new { schemaVersion = 1, service = "clio-connector", status = ready ? "ready" : connected ? "degraded" : "unavailable",
                observedAt = DateTimeOffset.UtcNow, version = Version, uptimeSeconds = (long)Math.Max(0, (DateTimeOffset.UtcNow - StartedAt).TotalSeconds),
                durationMs = elapsed.ElapsedMilliseconds, checks }, statusCode: ready ? 200 : 503);
        });
    }

    private static string SafeCode(Exception ex) => ex switch
    {
        OperationCanceledException => "timeout",
        TimeoutException => "timeout",
        PostgresException { SqlState: "42501" } => "permission_denied",
        PostgresException { SqlState: "42P01" or "3F000" or "42704" } => "schema_missing",
        NpgsqlException => "database_error",
        _ => "probe_failed"
    };
}
