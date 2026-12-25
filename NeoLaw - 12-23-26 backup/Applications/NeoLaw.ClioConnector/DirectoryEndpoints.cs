using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Npgsql;
using System.Globalization;
using System.Text.RegularExpressions;

// REPLACE the existing DirectoryEndpoints.cs in NeoLaw.ClioConnector with this file.
// Do NOT place this file inside the WPF MetroShell project.
// DEVELOPMENT ONLY: endpoints are unauthenticated; keep the connector bound to 127.0.0.1.
public static class DirectoryEndpoints
{
    // Display-only suggested casing for straightforward uppercase *personal* names.
    // Keep originalName and the review flag. Never update Clio or canonical names.
    // Special surname capitalization cannot be inferred reliably from all-caps source.
    private static string SuggestDisplayName(string original, string type)
    {
        if (!string.Equals(type, "Person", StringComparison.OrdinalIgnoreCase))
            return original;
        if (string.IsNullOrWhiteSpace(original) || original != original.ToUpperInvariant())
            return original;
        if (!original.Any(char.IsLetter)) return original;

        // Keep likely initials and known ambiguous family-name patterns in source case
        // pending human review rather than incorrectly asserting a legal spelling.
        if (Regex.IsMatch(original, @"\b(MC|MAC)[A-Z]+\b|\b[A-Z]\.|\b(VAN|VON|DE|DEL|DA|LA|LE)\b"))
            return original;
        return CultureInfo.GetCultureInfo("en-US").TextInfo.ToTitleCase(
            original.ToLowerInvariant());
    }

    public static void MapNeoLawDirectory(this WebApplication app)
    {
        app.MapGet("/directory/health", () => Results.Json(new
        {
            status = "ok",
            source = "NeoLaw PostgreSQL staging",
            searchVersion = "v6-display-preview"
        }));

        app.MapGet("/directory/contacts", async (string? q, IConfiguration config, CancellationToken ct) =>
        {
            q = (q ?? "").Trim();
            if (q.Length < 2) return Results.Json(Array.Empty<object>());
            if (q.Length > 100) return Results.BadRequest("Search phrase too long.");

            // Normalize search *comparisons*, never source payloads or displayed names.
            // PostgreSQL's POSIX [:alnum:] class permits letters/digits and helps
            // tolerate apostrophes, periods, whitespace and hyphens in names.
            const string normalize = "regexp_replace(lower(coalesce(payload->>'name','')), '[^[:alnum:]]+', '', 'g')";
            const string normalizeQ = "regexp_replace(lower(@q), '[^[:alnum:]]+', '', 'g')";
            var cs = config.GetConnectionString("NeoLaw");
            if (string.IsNullOrWhiteSpace(cs))
                return Results.Problem("Directory database is not configured.", statusCode: 503);

            await using var db = new NpgsqlConnection(cs);
            await db.OpenAsync(ct);

            string sql = $"""
                SELECT clio_contact_id,
                       coalesce(payload->>'name', '') AS name,
                       coalesce(payload->>'type', '') AS contact_type
                  FROM clio_source.contacts
                 WHERE length({normalizeQ}) >= 2
                   AND {normalize} LIKE '%' || {normalizeQ} || '%'
                 ORDER BY
                     CASE WHEN {normalize} = {normalizeQ} THEN 0
                          WHEN {normalize} LIKE {normalizeQ} || '%' THEN 1
                          ELSE 2 END,
                     name, clio_contact_id
                 LIMIT 12
                """;

            try
            {
                await using var cmd = new NpgsqlCommand(sql, db);
                cmd.Parameters.AddWithValue("q", q);
                var hits = new List<object>();
                await using var rd = await cmd.ExecuteReaderAsync(ct);
            
                while (await rd.ReadAsync(ct))
                {
                    // Keep the existing id/name JSON contract so MetroShell v4 needs no changes.
                    var original = rd.GetString(1);
                    var type = rd.GetString(2);
                    hits.Add(new
                    {
                        id = rd.GetInt64(0),
                        name = SuggestDisplayName(original, type),
                        originalName = original,
                        needsNameReview = type == "Person" && original.Any(char.IsLetter)
                            && original == original.ToUpperInvariant(),
                        type
                    });
                }
                return Results.Json(hits);
            }
            catch (OperationCanceledException)
                when (ct.IsCancellationRequested)
            {
                return Results.StatusCode(499);
            }

        });


        app.MapGet("/directory/contacts/{id:long}/summary",
            async (long id, IConfiguration config, CancellationToken ct) =>
            {
                if (id <= 0)
                    return Results.BadRequest("Invalid contact ID.");

                var cs = config.GetConnectionString("NeoLaw");

                if (string.IsNullOrWhiteSpace(cs))
                    return Results.Problem(
                "Directory database is not configured.",
                statusCode: 503);

                try
                {
                    await using var db = new NpgsqlConnection(cs);
                    await db.OpenAsync(ct);

                    const string sql = """
                        SELECT
                            payload #>> '{addresses,0,street}',
                            payload #>> '{addresses,0,city}',
                            payload #>> '{addresses,0,province}',
                            payload #>> '{addresses,0,postal_code}',
                            payload #>> '{phone_numbers,0,number}'
                        FROM clio_source.contacts
                        WHERE clio_contact_id = @id;
                        """;

                    await using var cmd = new NpgsqlCommand(sql, db);
                    cmd.Parameters.Add("id", NpgsqlTypes.NpgsqlDbType.Bigint)
                .Value = id;

                    await using var rd = await cmd.ExecuteReaderAsync(ct);

                    if (!await rd.ReadAsync(ct))
                        return Results.NotFound();

                    string Read(int i) =>
                rd.IsDBNull(i) ? "" : rd.GetString(i).Trim();

                    var street = Read(0);
                    var city = Read(1);
                    var province = Read(2);
                    var postalCode = Read(3);
                    var phone = Read(4);

                    var locality = string.Join(", ",
                new[] { city, province }
                    .Where(s => s.Length > 0));

                    var address = string.Join("\n",
                new[] {
                street,
                string.Join(" ",
                    new[] { locality, postalCode }
                        .Where(s => s.Length > 0))
                    }.Where(s => s.Length > 0));

                    return Results.Json(new
                    {
                        id,
                        address,
                        phone
                    });
                }
                catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
                {
                    return Results.StatusCode(499);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                $"Contact summary failed: {ex.GetType().Name}");

                    return Results.Problem(
                "Unable to retrieve contact details.",
                statusCode: 503);
                }
            });


        app.MapGet("/directory/attorneys",
            async (IConfiguration config, CancellationToken ct) =>
        {
            var cs = config.GetConnectionString("NeoLaw");

            if (string.IsNullOrWhiteSpace(cs))
                return Results.Problem(
                    "Directory database is not configured.",
                    statusCode: 503);

            try
            {
                await using var db = new NpgsqlConnection(cs);
                await db.OpenAsync(ct);

                const string sql = """
                SELECT attorney_id,
                        initials,
                        full_name,
                        clio_user_id
                    FROM directory.v_active_attorneys
                    ORDER BY sort_order, initials
                """;

                await using var cmd = new NpgsqlCommand(sql, db);
                await using var rd = await cmd.ExecuteReaderAsync(ct);

                var hits = new List<object>();

                while (await rd.ReadAsync(ct))
                {
                    hits.Add(new
                    {
                        id = rd.GetInt64(0),
                        initials = rd.GetString(1),
                        fullName = rd.GetString(2),
                        clioUserId = rd.IsDBNull(3)
                            ? (long?)null
                            : rd.GetInt64(3)
                    });
                }

                return Results.Json(hits);
            }
            catch (OperationCanceledException)
                when (ct.IsCancellationRequested)
            {
                return Results.StatusCode(499);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "Attorney directory lookup failed: " + ex);

                return Results.Problem(
                    "Attorney directory lookup failed.",
                    statusCode: 503);
            }
        });


        // Client-specific matters. Blank q returns the initial matter list, as a combo would.
        // Staged Clio IDs are bigint; nested JSON IDs are stored as text for comparison.
        app.MapGet("/directory/matters", async (long clientId, string? q,
            IConfiguration config, CancellationToken ct) =>
        {
            q = (q ?? "").Trim();
            if (clientId <= 0) return Results.BadRequest("Invalid client ID.");
            if (q.Length > 100) return Results.BadRequest("Search phrase too long.");

            var cs = config.GetConnectionString("NeoLaw");
            if (string.IsNullOrWhiteSpace(cs))
                return Results.Problem("Directory database is not configured.", statusCode: 503);

            try
            {
                await using var db = new NpgsqlConnection(cs);
                await db.OpenAsync(ct);
                // Parenthesize the JSON expressions explicitly. Do not coerce IDs to int.
                // ILIKE handles ordinary partial text matching; no text is changed in storage.
                const string sql = """
                    SELECT clio_matter_id,
                        concat_ws(' — ',
                            nullif(payload->>'display_number', ''),
                            nullif(payload->>'description', '')) AS display,
                        payload #>> '{responsible_attorney,id}'
                            AS responsible_attorney_id,
                        payload #>> '{responsible_attorney,name}'
                            AS responsible_attorney_name
                      FROM clio_source.matters
                     WHERE payload #>> '{client,id}' = @client_id
                       AND ( @query = ''
                             OR coalesce(payload->>'display_number', '') ILIKE '%' || @query || '%'
                             OR coalesce(payload->>'description', '') ILIKE '%' || @query || '%' )
                     ORDER BY (payload->>'display_number') NULLS LAST, clio_matter_id
                     LIMIT 100
                    """;
                await using var cmd = new NpgsqlCommand(sql, db);
                cmd.Parameters.Add("client_id", NpgsqlTypes.NpgsqlDbType.Text)
                    .Value = clientId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                cmd.Parameters.Add("query", NpgsqlTypes.NpgsqlDbType.Text).Value = q;

                var hits = new List<object>();
                await using var rd = await cmd.ExecuteReaderAsync(ct);
                while (await rd.ReadAsync(ct))
                {
                    string display = rd.IsDBNull(1) ? "(Unlabeled matter)" : rd.GetString(1);
                    long? responsibleAttorneyId = null;

                    if (!rd.IsDBNull(2) &&
                        long.TryParse(rd.GetString(2), out long attorneyId))
                    {
                        responsibleAttorneyId = attorneyId;
                    }

                    hits.Add(new
                    {
                        id = rd.GetInt64(0),
                        display,
                        responsibleAttorneyId,
                        responsibleAttorneyName =
                            rd.IsDBNull(3) ? null : rd.GetString(3)
                    });
                }
                return Results.Json(hits);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return Results.StatusCode(499); // Client disconnected/canceled.
            }
            catch (PostgresException ex)
            {
                // No private case descriptions or SQL parameter values logged.
                System.Diagnostics.Debug.WriteLine(
                    $"Matter lookup PostgreSQL SQLSTATE={ex.SqlState}, Message={ex.MessageText}");
                return Results.Problem("Matter lookup database query failed; see Debug Output.", statusCode: 503);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Matter lookup failed: {ex.GetType().Name}: {ex.Message}");
                return Results.Problem("Matter lookup failed; see Debug Output.", statusCode: 503);
            }
        });

        // Aggregate-only diagnostics. No names, addresses or personal details returned.
        app.MapGet("/directory/quality", async (IConfiguration config, CancellationToken ct) =>
        {
            var cs = config.GetConnectionString("NeoLaw");
            if (string.IsNullOrWhiteSpace(cs))
                return Results.Problem("Directory database is not configured.", statusCode: 503);

            await using var db = new NpgsqlConnection(cs);
            await db.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("""
                SELECT count(*) AS total,
                       count(*) FILTER (WHERE payload->>'type' = 'Person') AS people,
                       count(*) FILTER (WHERE payload->>'type' = 'Company') AS companies,
                       count(*) FILTER (
                           WHERE payload->>'type' = 'Person'
                             AND nullif(btrim(coalesce(payload->>'name','')), '') IS NOT NULL
                             AND upper(payload->>'name') = payload->>'name'
                             AND lower(payload->>'name') <> payload->>'name'
                       ) AS uppercase_person_names,
                       count(*) FILTER (
                           WHERE jsonb_array_length(
                               CASE WHEN jsonb_typeof(payload->'email_addresses')='array'
                                    THEN payload->'email_addresses' ELSE '[]'::jsonb END
                           ) > 0
                       ) AS with_email_entries,
                       count(*) FILTER (
                           WHERE jsonb_array_length(
                               CASE WHEN jsonb_typeof(payload->'phone_numbers')='array'
                                    THEN payload->'phone_numbers' ELSE '[]'::jsonb END
                           ) > 0
                       ) AS with_phone_entries,
                       count(*) FILTER (
                           WHERE jsonb_array_length(
                               CASE WHEN jsonb_typeof(payload->'addresses')='array'
                                    THEN payload->'addresses' ELSE '[]'::jsonb END
                           ) > 0
                       ) AS with_address_entries
                FROM clio_source.contacts
                """, db);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            await rd.ReadAsync(ct);
            return Results.Json(new
            {
                source = "Clio staged contacts",
                note = "Potential review counts; original Clio values remain unchanged.",
                total = rd.GetInt64(0),
                people = rd.GetInt64(1),
                companies = rd.GetInt64(2),
                uppercasePersonNames = rd.GetInt64(3),
                contactsWithEmailEntries = rd.GetInt64(4),
                contactsWithPhoneEntries = rd.GetInt64(5),
                contactsWithAddressEntries = rd.GetInt64(6)
            });
        });
    }
}
