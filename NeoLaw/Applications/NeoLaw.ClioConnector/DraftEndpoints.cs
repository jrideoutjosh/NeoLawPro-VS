using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

// DEVELOPMENT ONLY: the existing connector is bound to 127.0.0.1.
// Workstation/user scope is a recovery convenience, NOT authenticated identity.
public static class DraftEndpoints
{
    public sealed record DraftEnvelope(Guid Key, string Owner, string Status, JsonElement Snapshot);

    public static void MapNeoLawDrafts(this WebApplication app)
    {
        app.MapPut("/pos/drafts", async (DraftEnvelope request, HttpContext http, IConfiguration config,
            ILoggerFactory loggerFactory, CancellationToken ct) =>
        {
            if (!AuthEndpoints.OwnsDraft(http, request.Owner)) return Results.StatusCode(403);
            if (request.Key == Guid.Empty || string.IsNullOrWhiteSpace(request.Owner) || request.Owner.Length > 300 ||
                request.Status is not ("in_progress" or "discarded") ||
                request.Snapshot.ValueKind != JsonValueKind.Object ||
                !request.Snapshot.TryGetProperty("clientId", out var client) ||
                client.ValueKind != JsonValueKind.Number || !client.TryGetInt64(out var clientId) || clientId <= 0)
                return Results.BadRequest("Invalid draft identity or snapshot.");
            string json = request.Snapshot.GetRawText();
            if (System.Text.Encoding.UTF8.GetByteCount(json) > 262144)
                return Results.BadRequest("Draft snapshot exceeds 256 KiB.");
            var cs = config.GetConnectionString("NeoLaw");
            if (string.IsNullOrWhiteSpace(cs)) return Results.Problem("Draft database unavailable.", statusCode: 503);
            try
            {
                await using var db = new NpgsqlConnection(cs);
                await db.OpenAsync(ct);
                await using var tx = await db.BeginTransactionAsync(ct);
                // First update the existing key. Never revive a discarded draft or change its client.
                const string update = """
                    UPDATE neolaw.pos_receipt_drafts
                       SET snapshot = @snapshot, status = @status, updated_at = now(),
                           discarded_at = CASE WHEN @status = 'discarded' THEN coalesce(discarded_at, now()) ELSE NULL END
                     WHERE draft_key = @key AND workstation_user = @owner AND client_id = @client
                       AND (status = 'in_progress' OR (status = 'discarded' AND @status = 'discarded'))
                    RETURNING draft_number, updated_at, created_at
                    """;
                const string insert = """
                    INSERT INTO neolaw.pos_receipt_drafts (draft_key, workstation_user, client_id, status, snapshot, discarded_at)
                    VALUES (@key, @owner, @client, @status, @snapshot, CASE WHEN @status = 'discarded' THEN now() ELSE NULL END)
                    ON CONFLICT (draft_key) DO NOTHING
                    RETURNING draft_number, updated_at, created_at
                    """;
                async Task<(long Number, DateTime Updated, DateTime Created)?> ExecuteAsync(string sql)
                {
                    await using var cmd = new NpgsqlCommand(sql, db, tx);
                    cmd.Parameters.AddWithValue("key", request.Key);
                    cmd.Parameters.AddWithValue("owner", request.Owner);
                    cmd.Parameters.AddWithValue("client", clientId);
                    cmd.Parameters.AddWithValue("status", request.Status);
                    cmd.Parameters.AddWithValue("snapshot", NpgsqlDbType.Jsonb, json);
                    await using var rd = await cmd.ExecuteReaderAsync(ct);
                    return await rd.ReadAsync(ct) ? (rd.GetInt64(0), rd.GetDateTime(1), rd.GetDateTime(2)) : null;
                }
                var saved = await ExecuteAsync(update) ?? await ExecuteAsync(insert);
                if (saved is null) return Results.Conflict("Draft is no longer editable or its identity does not match.");
                await tx.CommitAsync(ct);
                return Results.Json(new
                {
                    key = request.Key,
                    number = saved.Value.Number,
                    updatedAt = saved.Value.Updated,
                    createdAt = saved.Value.Created,
                    snapshot = request.Snapshot
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception ex)
            {
                // Do not log draft contents, payment references, or connection strings.
                loggerFactory.CreateLogger("NeoLaw.Drafts").LogError("Draft write failed: {Kind} / {SqlState}", ex.GetType().Name, (ex as PostgresException)?.SqlState);
                return Results.Problem("Draft save failed. Check database permissions and connector diagnostics.", statusCode: 503);
            }
        });

        app.MapGet("/pos/drafts", async (string owner, HttpContext http, IConfiguration config, ILoggerFactory loggerFactory, CancellationToken ct) =>
        {
            if (!AuthEndpoints.OwnsDraft(http, owner)) return Results.StatusCode(403);
            if (string.IsNullOrWhiteSpace(owner) || owner.Length > 300) return Results.BadRequest("Invalid recovery scope.");
            var cs = config.GetConnectionString("NeoLaw");
            if (string.IsNullOrWhiteSpace(cs)) return Results.Problem("Draft database unavailable.", statusCode: 503);
            try
            {
                await using var db = new NpgsqlConnection(cs);
                await db.OpenAsync(ct);
                const string sql = """
                    SELECT draft_key, draft_number, updated_at, created_at, snapshot
                    FROM neolaw.pos_receipt_drafts
                    WHERE workstation_user = @owner AND status = 'in_progress'
                    ORDER BY updated_at DESC LIMIT 50
                    """;
                await using var cmd = new NpgsqlCommand(sql, db);
                cmd.Parameters.AddWithValue("owner", owner);
                await using var rd = await cmd.ExecuteReaderAsync(ct);
                var rows = new List<object>();
                while (await rd.ReadAsync(ct))
                {
                    using var doc = JsonDocument.Parse(rd.GetString(4));
                    rows.Add(new
                    {
                        key = rd.GetGuid(0),
                        number = rd.GetInt64(1),
                        updatedAt = rd.GetDateTime(2),
                        createdAt = rd.GetDateTime(3),
                        snapshot = doc.RootElement.Clone()
                    });
                }
                return Results.Json(rows);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Results.StatusCode(499); }
            catch (Exception ex)
            {
                loggerFactory.CreateLogger("NeoLaw.Drafts").LogError("Draft recovery failed: {Kind} / {SqlState}", ex.GetType().Name, (ex as PostgresException)?.SqlState);
                return Results.Problem("Draft recovery unavailable.", statusCode: 503);
            }
        });
    }
}
