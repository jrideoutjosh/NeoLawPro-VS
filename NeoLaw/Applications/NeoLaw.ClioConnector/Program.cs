
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

var builder = WebApplication.CreateBuilder(args);

// Local development only. No network or public listener.
builder.WebHost.UseUrls("http://127.0.0.1:8765");
builder.Services.AddHttpClient();

var app = builder.Build();
app.UseRouting();
app.UseNeoLawSecurityGate();

const string ClioBase = "https://app.clio.com";

string clientId = app.Configuration["Clio:ClientId"] ?? "";
string clientSecret = app.Configuration["Clio:ClientSecret"] ?? "";
string redirectUri = app.Configuration["Clio:RedirectUri"] ?? "";

if (string.IsNullOrWhiteSpace(clientId) ||
    string.IsNullOrWhiteSpace(clientSecret) ||
    redirectUri != "http://127.0.0.1:8765/clio/callback")
{
    throw new InvalidOperationException(
        "Check Clio credentials and RedirectUri in User Secrets.");
}

// For this prototype, tokens never leave process memory.
string? accessToken = null;
string? pendingState = null;
DateTimeOffset stateExpires = DateTimeOffset.MinValue;

// Start authorization.
app.MapGet("/clio/connect", () =>
{
    pendingState = Convert.ToHexString(
        RandomNumberGenerator.GetBytes(32));

    stateExpires = DateTimeOffset.UtcNow.AddMinutes(10);

    string url = ClioBase + "/oauth/authorize" +
        "?response_type=code" +
        "&client_id=" + Uri.EscapeDataString(clientId) +
        "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
        "&state=" + Uri.EscapeDataString(pendingState) +
        "&redirect_on_decline=true";

    return Results.Redirect(url);
});

// Clio redirects the browser here after approval.
app.MapGet("/clio/callback", async (
    HttpRequest request,
    IHttpClientFactory httpFactory) =>
{
    string? state = request.Query["state"];
    string? code = request.Query["code"];
    string? error = request.Query["error"];

    bool validState =
        pendingState != null &&
        state != null &&
        stateExpires > DateTimeOffset.UtcNow &&
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(pendingState),
            System.Text.Encoding.UTF8.GetBytes(state));

    // One-time use of the authorization state.
    pendingState = null;

    if (!validState)
        return Results.BadRequest(
            "OAuth state is missing, expired, or invalid.");

    if (!string.IsNullOrEmpty(error))
        return Results.BadRequest(
            "Clio authorization was declined or failed.");

    if (string.IsNullOrEmpty(code))
        return Results.BadRequest(
            "Clio did not return an authorization code.");

    using var form = new FormUrlEncodedContent(
        new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret,
            ["code"] = code,
            ["redirect_uri"] = redirectUri
        });

    var http = httpFactory.CreateClient();

    using var response = await http.PostAsync(
        ClioBase + "/oauth/token", form);

    if (!response.IsSuccessStatusCode)
    {
        string errorBody =
            await response.Content.ReadAsStringAsync();

        System.Diagnostics.Debug.WriteLine(
            $"Clio Contacts HTTP {(int)response.StatusCode}: " +
            errorBody);

        return Results.Problem(
            "Clio Contacts returned HTTP " +
            (int)response.StatusCode +
            ". See Visual Studio Output for details.",
            statusCode: 502);
    }

    using var document = JsonDocument.Parse(
        await response.Content.ReadAsStringAsync());

    if (!document.RootElement.TryGetProperty(
        "access_token", out var tokenElement))
    {
        return Results.Problem(
            "Token response contained no access token.");
    }

    accessToken = tokenElement.GetString();

    return Results.Content(
        """
        <html>
        <body style="background:#101723;color:#E7EDF5;
                     font-family:Segoe UI;padding:35px">
        <h2>NeoLaw / Clio</h2>
        <p>Authorization succeeded.</p>
        <p>Your access token is held in memory only.</p>
        <p><a style="color:#73B6FF"
              href="/clio/test">Test Clio Connection</a></p>
        </body>
        </html>
        """,
        "text/html");
});

// Confirm authorization using Clio's current user endpoint.
app.MapGet("/clio/test", async (
    IHttpClientFactory httpFactory) =>
{
    if (string.IsNullOrEmpty(accessToken))
        return Results.Unauthorized();

    var http = httpFactory.CreateClient();

    using var request = new HttpRequestMessage(
        HttpMethod.Get,
        ClioBase + "/api/v4/users/who_am_i");

    request.Headers.Authorization =
        new AuthenticationHeaderValue(
            "Bearer", accessToken);

    using var response = await http.SendAsync(request);

    if (!response.IsSuccessStatusCode)
        return Results.Problem(
            "Clio API returned HTTP " +
            (int)response.StatusCode,
            statusCode: 502);

    using var document = JsonDocument.Parse(
        await response.Content.ReadAsStringAsync());

    var data = document.RootElement
        .GetProperty("data").Clone();

    return Results.Json(new
    {
        connected = true,
        message = "NeoLaw successfully queried Clio Manage.",
        user = data
    });
});

// Read-only sample of five contacts.
app.MapGet("/clio/contacts", async (
    IHttpClientFactory httpFactory) =>
{
    if (string.IsNullOrEmpty(accessToken))
        return Results.Unauthorized();

    var http = httpFactory.CreateClient();

    const string fields =
        "id,etag,name,type,first_name,last_name," +
        "email_addresses{id,name,address}," +
        "phone_numbers{id,name,number}," +
        "addresses{id,name,street,city,province,postal_code,country}," +
        "company{id,name}," +
        "created_at,updated_at";


    using var request = new HttpRequestMessage(
        HttpMethod.Get,
        ClioBase +
        "/api/v4/contacts.json?limit=5&fields=" +
        "?limit=5&fields=" + Uri.EscapeDataString(fields));

    request.Headers.Authorization =
        new AuthenticationHeaderValue(
            "Bearer", accessToken);

    using var response = await http.SendAsync(request);


    if (!response.IsSuccessStatusCode)
    {
        string errorBody =
            await response.Content.ReadAsStringAsync();

        System.Diagnostics.Debug.WriteLine(
            $"CLIO CONTACTS ERROR [{(int)response.StatusCode}]: " +
            errorBody);

        return Results.Problem(
            $"Clio returned HTTP {(int)response.StatusCode}. " +
            "See Visual Studio Debug Output.",
            statusCode: 502);
    }


    using var document = JsonDocument.Parse(
        await response.Content.ReadAsStringAsync());

    var data = document.RootElement
        .GetProperty("data").Clone();

    return Results.Json(new
    {
        source = "Clio Manage",
        readOnly = true,
        contacts = data
    });
});


app.MapGet("/clio/matters", async (
    IHttpClientFactory httpFactory) =>
{
    if (string.IsNullOrEmpty(accessToken))
        return Results.Unauthorized();

    var http = httpFactory.CreateClient();

    const string fields =
        "id,display_number,description,status," +
        "client{id,name}," +
        "responsible_attorney{id,name}";

    string url =
        ClioBase + "/api/v4/matters.json" +
        "?limit=5&order=id(desc)" +
        "&fields=" + Uri.EscapeDataString(fields);

    using var request = new HttpRequestMessage(
        HttpMethod.Get, url);

    request.Headers.Authorization =
        new AuthenticationHeaderValue(
            "Bearer", accessToken);

    using var response = await http.SendAsync(request);

    if (!response.IsSuccessStatusCode)
    {
        System.Diagnostics.Debug.WriteLine(
            "Clio Matters HTTP " +
            (int)response.StatusCode + ": " +
            await response.Content.ReadAsStringAsync());

        return Results.Problem(
            "Clio Matters returned HTTP " +
            (int)response.StatusCode +
            ". See Debug Output.",
            statusCode: 502);
    }

    using var document = JsonDocument.Parse(
        await response.Content.ReadAsStringAsync());

    return Results.Json(new
    {
        source = "Clio Manage",
        readOnly = true,
        matters = document.RootElement
            .GetProperty("data").Clone()
    });
});


app.MapGet("/clio/inventory", async (
    IHttpClientFactory httpFactory) =>
{
    if (string.IsNullOrEmpty(accessToken))
        return Results.Unauthorized();

    var http = httpFactory.CreateClient();

    async Task<List<JsonElement>> ReadAllAsync(
        string endpoint,
        string fields)
    {
        var records = new List<JsonElement>();

        string? url = ClioBase + "/api/v4/" +
            endpoint + ".json?limit=200&order=id(asc)" +
            "&fields=" + Uri.EscapeDataString(fields);

        int pages = 0;

        while (url != null)
        {
            if (++pages > 1000)
                throw new Exception(
                    "Inventory exceeded the page safety limit.");

            if (!Uri.TryCreate(
                    url, UriKind.Absolute, out var target) ||
                target.Scheme != Uri.UriSchemeHttps ||
                target.Host != "app.clio.com" ||
                target.AbsolutePath
                    .StartsWith("/api/v4/",
                        StringComparison.Ordinal) == false)
            {
                throw new Exception(
                    "Unexpected Clio pagination URL.");
            }

            using var request =
                new HttpRequestMessage(HttpMethod.Get, target);

            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", accessToken);

            using var response =
                await http.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(
                    $"Clio {endpoint} returned HTTP " +
                    (int)response.StatusCode);
            }

            using var doc = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync());

            foreach (var item in doc.RootElement
                .GetProperty("data").EnumerateArray())
            {
                records.Add(item.Clone());
            }

            url = null;

            if (doc.RootElement.TryGetProperty(
                    "meta", out var meta) &&
                meta.TryGetProperty(
                    "paging", out var paging) &&
                paging.TryGetProperty(
                    "next", out var next) &&
                next.ValueKind == JsonValueKind.String)
            {
                url = next.GetString();
            }
        }

        return records;
    }

    try
    {
        var contacts = await ReadAllAsync(
            "contacts", "id");

        var matters = await ReadAllAsync(
            "matters",
            "id,status,description," +
            "client{id},responsible_attorney{id}");

        bool MissingRelation(JsonElement matter, string name)
        {
            return !matter.TryGetProperty(
                       name, out var value) ||
                   value.ValueKind == JsonValueKind.Null ||
                   value.ValueKind == JsonValueKind.Undefined;
        }

        bool MissingDescription(JsonElement matter)
        {
            return !matter.TryGetProperty(
                       "description", out var value) ||
                   value.ValueKind == JsonValueKind.Null ||
                   string.IsNullOrWhiteSpace(
                       value.GetString());
        }

        int openMatters = matters.Count(m =>
            m.TryGetProperty("status", out var status) &&
            string.Equals(
                status.GetString(), "Open",
                StringComparison.OrdinalIgnoreCase));

        int missingClients = matters.Count(m =>
            MissingRelation(m, "client"));

        int missingAttorneys = matters.Count(m =>
            MissingRelation(m, "responsible_attorney"));

        int missingDescriptions = matters.Count(
            MissingDescription);

        int distinctMatterClients = matters
            .Where(m => !MissingRelation(m, "client"))
            .Select(m => m.GetProperty("client")
                .GetProperty("id").GetInt64())
            .Distinct()
            .Count();

        return Results.Json(new
        {
            source = "Clio Manage",
            readOnly = true,
            inventoryDateUtc = DateTimeOffset.UtcNow,
            contacts = new
            {
                total = contacts.Count
            },
            matters = new
            {
                total = matters.Count,
                open = openMatters,
                otherStatuses = matters.Count - openMatters,
                missingClients,
                missingAttorneys,
                missingDescriptions,
                distinctMatterClients
            }
        });
    }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine(
            "Clio inventory failed: " + ex.Message);

        return Results.Problem(
            "Inventory could not complete. " +
            "See Visual Studio Debug Output.",
            statusCode: 502);
    }
});


app.MapGet("/db/test", async (IConfiguration config) =>
{
    string? connectionString =
        config.GetConnectionString("NeoLaw");

    if (string.IsNullOrWhiteSpace(connectionString))
    {
        return Results.Problem(
            "NeoLaw connection string is not configured.",
            statusCode: 500);
    }

    try
    {
        await using var connection =
            new NpgsqlConnection(connectionString);

        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            """
            SELECT
                current_database(),
                (SELECT COUNT(*)
                 FROM clio_source.contacts),
                (SELECT COUNT(*)
                 FROM clio_source.matters)
            """,
            connection);

        await using var reader =
            await command.ExecuteReaderAsync();

        await reader.ReadAsync();

        return Results.Json(new
        {
            connected = true,
            database = reader.GetString(0),
            stagedContacts = reader.GetInt64(1),
            stagedMatters = reader.GetInt64(2)
        });
    }
    catch (PostgresException ex)
    {
        System.Diagnostics.Debug.WriteLine(
            $"PostgreSQL SQLSTATE: {ex.SqlState}");

        return Results.Problem(
            "PostgreSQL rejected the connection or query.",
            statusCode: 503);
    }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine(
            $"Database connection failed: {ex.GetType().Name}");

        return Results.Problem(
            "Database connection failed. See Debug Output.",
            statusCode: 503);
    }
});


app.MapPost("/clio/import", async (
    IHttpClientFactory httpFactory,
    IConfiguration configuration) =>
{
    if (string.IsNullOrWhiteSpace(accessToken))
        return Results.Unauthorized();

    string? connectionString =
        configuration.GetConnectionString("NeoLaw");

    if (string.IsNullOrWhiteSpace(connectionString))
        return Results.Problem(
            "Database connection is not configured.",
            statusCode: 500);

    var http = httpFactory.CreateClient();
    var results = new List<object>();

    // Only these two known tables may receive writes.
    var entities = new[]
    {
        (Endpoint: "contacts", Table: "contacts",
         IdColumn: "clio_contact_id"),
        (Endpoint: "matters", Table: "matters",
         IdColumn: "clio_matter_id")
    };

    foreach (var entity in entities)
    {
        long runId = 0;
        long imported = 0;

        try
        {
            await using var db =
                new NpgsqlConnection(connectionString);

            await db.OpenAsync();

            // Record the start before importing.
            await using (var start = new NpgsqlCommand(
                """
                INSERT INTO clio_source.sync_runs
                    (entity_type, status)
                VALUES (@type, 'running')
                RETURNING sync_run_id
                """, db))
            {
                start.Parameters.AddWithValue(
                    "type", entity.Endpoint);

                runId = (long)(await start.ExecuteScalarAsync())!;
            }

            // Each entity is imported atomically.
            await using var tx =
                await db.BeginTransactionAsync();


            string contactFields =
                "id,etag,name,type,first_name,last_name," +
                "email_addresses{id,name,address}," +
                "phone_numbers{id,name,number}," +
                "addresses{id,name,street,city,province,postal_code,country}," +
                "company{id,name}," +
                "created_at,updated_at";

            string matterFields =
                "id,etag,display_number,description,status," +
                "client{id,name},responsible_attorney{id,name}," +
                "created_at,updated_at";

            string? url =
                $"{ClioBase}/api/v4/{entity.Endpoint}.json" +
                "?limit=200&order=id(asc)";

            if (entity.Endpoint == "contacts")
                url += "&fields=" + Uri.EscapeDataString(contactFields);
            else if (entity.Endpoint == "matters")
                url += "&fields=" + Uri.EscapeDataString(matterFields);

            int pages = 0;

            while (!string.IsNullOrWhiteSpace(url))
            {
                if (++pages > 1000)
                    throw new InvalidOperationException(
                        "Pagination safety limit exceeded.");

                if (!Uri.TryCreate(url, UriKind.Absolute,
                    out var target) ||
                    target.Scheme != Uri.UriSchemeHttps ||
                    target.Host != "app.clio.com" ||
                    !target.AbsolutePath.StartsWith(
                        "/api/v4/",
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "Unexpected pagination URL.");
                }

                using var request = new HttpRequestMessage(
                    HttpMethod.Get, target);

                request.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Bearer", accessToken);

                using var response =
                    await http.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException(
                        $"Clio returned HTTP {(int)response.StatusCode}");

                using var document = JsonDocument.Parse(
                    await response.Content.ReadAsStringAsync());

                foreach (var record in document.RootElement
                    .GetProperty("data").EnumerateArray())
                {
                    long clioId =
                        record.GetProperty("id").GetInt64();

                    string json = record.GetRawText();

                    // Table and column names come exclusively
                    // from the hard-coded allowlist above.
                    string sql = $"""
                        INSERT INTO clio_source.{entity.Table}
                            ({entity.IdColumn}, payload,
                             last_seen_run_id)
                        VALUES (@id, @payload, @run)
                        ON CONFLICT ({entity.IdColumn})
                        DO UPDATE SET
                            payload = EXCLUDED.payload,
                            last_seen_at = now(),
                            last_seen_run_id =
                                EXCLUDED.last_seen_run_id
                        """;

                    await using var command =
                        new NpgsqlCommand(sql, db, tx);

                    command.Parameters.AddWithValue(
                        "id", clioId);

                    command.Parameters.Add(
                        "payload", NpgsqlDbType.Jsonb)
                        .Value = json;

                    command.Parameters.AddWithValue(
                        "run", runId);

                    await command.ExecuteNonQueryAsync();
                    imported++;
                }

                url = null;

                if (document.RootElement.TryGetProperty(
                        "meta", out var meta) &&
                    meta.TryGetProperty(
                        "paging", out var paging) &&
                    paging.TryGetProperty(
                        "next", out var next) &&
                    next.ValueKind == JsonValueKind.String)
                {
                    url = next.GetString();
                }
            }

            await tx.CommitAsync();

            await using (var finish = new NpgsqlCommand(
                """
                UPDATE clio_source.sync_runs
                SET status = 'completed',
                    finished_at = now(),
                    record_count = @count
                WHERE sync_run_id = @run
                """, db))
            {
                finish.Parameters.AddWithValue(
                    "count", imported);

                finish.Parameters.AddWithValue(
                    "run", runId);

                await finish.ExecuteNonQueryAsync();
            }

            results.Add(new
            {
                entity = entity.Endpoint,
                status = "completed",
                records = imported
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Clio import ({entity.Endpoint}): {ex}");

            if (runId != 0)
            {
                try
                {
                    await using var errorDb =
                        new NpgsqlConnection(connectionString);

                    await errorDb.OpenAsync();

                    await using var failure =
                        new NpgsqlCommand(
                        """
                        UPDATE clio_source.sync_runs
                        SET status = 'failed',
                            finished_at = now(),
                            error_summary = @error
                        WHERE sync_run_id = @run
                        """, errorDb);

                    failure.Parameters.AddWithValue(
                        "error",
                        ex.GetType().Name + ": " + ex.Message);

                    failure.Parameters.AddWithValue(
                        "run", runId);

                    await failure.ExecuteNonQueryAsync();
                }
                catch (Exception auditEx)
                {
                    System.Diagnostics.Debug.WriteLine(
                        "Could not record import failure: " +
                        auditEx.GetType().Name);
                }
            }

            return Results.Problem(
                $"Import stopped during {entity.Endpoint}. " +
                "See Visual Studio Debug Output. " +
                "No canonical NeoLaw records were changed.",
                statusCode: 502);
        }
    }

    return Results.Json(new
    {
        source = "Clio Manage",
        destination = "neolaw_dev",
        importedAtUtc = DateTimeOffset.UtcNow,
        results
    });
});

app.MapNeoLawDirectory();
app.MapNeoLawDrafts();
app.MapNeoLawHealth();
app.MapNeoLawReceipts();
app.MapNeoLawReceiptDocuments();
app.MapNeoLawDeposits();
app.MapNeoLawDocumentIssuance();
app.MapNeoLawIndependentBinder();
app.MapNeoLawDepositEvidence();
app.MapNeoLawCorrections();
app.MapNeoLawAuth();
app.MapNeoLawStaffAdmin();

//var postingCs =
//    app.Configuration.GetConnectionString("NeoLaw");

//var postingDatabase =
//    string.IsNullOrWhiteSpace(postingCs)
//        ? "(not configured)"
//        : new Npgsql.NpgsqlConnectionStringBuilder(
//            postingCs).Database;

//System.Diagnostics.Debug.WriteLine(
//    $"POS Posting Environment: {app.Environment.EnvironmentName}");

//System.Diagnostics.Debug.WriteLine(
//    $"POS Posting Enabled: " +
//    $"{app.Configuration["PosPosting:Enabled"]}");

//System.Diagnostics.Debug.WriteLine(
//    $"POS Posting Expected Database: " +
//    $"{app.Configuration["PosPosting:TestDatabase"]}");

//System.Diagnostics.Debug.WriteLine(
//    $"POS Posting Actual Database: {postingDatabase}");

app.Run();
