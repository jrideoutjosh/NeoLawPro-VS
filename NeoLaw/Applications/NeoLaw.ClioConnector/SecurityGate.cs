using System.Text.Json;
using Npgsql;
using Microsoft.AspNetCore.Routing;

public static partial class AuthEndpoints
{
    // Install after UseRouting and before endpoint execution. No optional bypass.
    public static void UseNeoLawSecurityGate(this WebApplication app)
    {
        bool dev = app.Environment.IsDevelopment();
        app.Use(async (h, next) =>
        {
            var path = h.Request.Path;
            bool pos = path.StartsWithSegments("/pos");
            bool directory = path.StartsWithSegments("/directory");
            bool legacy = path.StartsWithSegments("/clio") || path.StartsWithSegments("/db");
            if (!pos && !directory && !legacy && !path.StartsWithSegments("/health/posting")) { await next(h); return; }
            if (!Allowed(h, h.RequestServices.GetRequiredService<IConfiguration>(), dev, out string cs)) { h.Response.StatusCode = 403; return; }
            var digest = Digest(h);
            if (digest is null) { h.Response.StatusCode = 401; return; }
            string route = ((h.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "").TrimEnd('/').ToLowerInvariant();
            string method = h.Request.Method;
            string[]? required = (method, route) switch
            {
                ("GET", "/directory/contacts" or "/directory/contacts/{id:long}/summary" or "/directory/matters" or "/directory/attorneys") => ["receipt.read"],
                ("GET", "/directory/health" or "/directory/quality") => ["settings.manage"],
                ("GET", "/health/posting") => ["receipt.post"],
                ("GET", "/pos/drafts") or ("PUT", "/pos/drafts") or ("POST", "/pos/receipts/post") or ("GET", "/pos/receipts/by-draft/{key:guid}") => ["receipt.post"],
                ("GET", "/pos/receipt-documents" or "/pos/receipt-documents/{number:long}" or "/pos/corrections/receipt/{number:long}") => ["receipt.read"],
                ("GET", "/pos/deposits/pending") or ("POST", "/pos/deposits/finalize") => ["deposit.prepare"],
                ("GET", "/pos/deposits" or "/pos/deposits/{id:long}" or "/pos/deposits/by-key/{key:guid}" or "/pos/corrections/deposit/{id:long}") => ["deposit.read"],
                ("GET", "/pos/binder/queue" or "/pos/binder/preview" or "/pos/binder/history" or "/pos/binder/issuances/by-key/{key:guid}") or
                ("POST", "/pos/binder/issue" or "/pos/binder/issuances/by-key/{key:guid}/outcome") => ["receipt.read", "deposit.read", "deposit.print"],
                ("GET", "/pos/deposits/{id:long}/binder-packet/preview") or ("POST", "/pos/deposits/{id:long}/binder-packet/issue") => ["receipt.read", "deposit.read", "deposit.print"],
                ("GET", "/pos/deposits/{id:long}/itemization/preview" or "/pos/document-issuances/by-key/{key:guid}") => ["deposit.read", "deposit.print"],
                ("POST", "/pos/deposits/{id:long}/itemization/issue" or "/pos/document-issuances/by-key/{key:guid}/outcome") => ["deposit.read", "deposit.print"],
                ("GET", "/pos/deposits/{id:long}/evidence" or "/pos/deposits/{id:long}/acknowledgments/{documentid:long}") => ["deposit.evidence.read"],
                ("POST", "/pos/deposits/{id:long}/cash-count") => ["deposit.cash_verify"],
                ("POST", "/pos/deposits/{id:long}/acknowledgments") => ["deposit.evidence.write"],
                ("GET", "/pos/corrections/health") => ["receipt.read"],
                // Both permissions are held by exactly the same roles in Release 1.
                ("POST", "/pos/corrections") => ["receipt.void", "instrument.return"],
                _ => legacy ? ["settings.manage"] : null
            };
            if (required is null) { h.Response.StatusCode = 403; return; }
            // Polls and autosave must not extend idle lifetime. Other protected requests count as activity.
            bool passive = route is "/health/posting" or "/pos/drafts" or "/pos/corrections/health" or "/pos/binder/queue";
            try
            {
                await using var db = new NpgsqlConnection(cs); await db.OpenAsync(h.RequestAborted);
                var raw = await Scalar(db, null, passive ? "SELECT neolaw_auth.session_probe_v1(@d)::text" : "SELECT neolaw_auth.session_info_v1(@d)::text", h.RequestAborted, ("d", digest));
                if (raw is not string json) { h.Response.StatusCode = 401; return; }
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var permissions = root.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()).ToHashSet(StringComparer.Ordinal);
                if (!required.All(p => permissions.Contains(p))) { h.Response.StatusCode = 403; return; }
                h.Items["NeoLaw.StaffId"] = root.GetProperty("staffId").GetInt64();
            }
            catch (OperationCanceledException) when (h.RequestAborted.IsCancellationRequested) { return; }
            catch (Exception) { h.Response.StatusCode = 503; return; }
            await next(h);
        });
        app.MapGet("/auth/probe", async (HttpContext h, IConfiguration c, CancellationToken ct) =>
        {
            if (!Allowed(h, c, dev, out string cs)) return Results.StatusCode(403);
            var digest = Digest(h); if (digest is null) return Results.Unauthorized();
            try
            {
                await using var db = new NpgsqlConnection(cs); await db.OpenAsync(ct);
                var raw = await Scalar(db, null, "SELECT neolaw_auth.session_probe_v1(@d)::text", ct, ("d", digest));
                return raw is string json ? Results.Content(json, "application/json") : Results.Unauthorized();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception) { return Unavailable(); }
        });
    }
    internal static bool OwnsDraft(HttpContext h, string? owner) => h.Items.TryGetValue("NeoLaw.StaffId", out var id) && id is long staff && owner == $"staff:{staff}";
}
