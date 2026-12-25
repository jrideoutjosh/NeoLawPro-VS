# NeoLaw Live Directory — Metro Shell v4 (development slice)

This builds on the **working v3 Metro shell** without changing tile layout, ribbon pinning, animations, workspace collapse, or financial-posting restrictions. It adds *client autocomplete* and *client-filtered optional matter selection* backed by Clio source records in PostgreSQL.

## 1. Server: NeoLaw.ClioConnector

1. From the `Connector_Additions` folder, copy `DirectoryEndpoints.cs` into your **existing** `NeoLaw.ClioConnector` project. **Do not create a second Program.cs.** Npgsql must already be installed, and your existing User Secrets `ConnectionStrings:NeoLaw` must still work.
2. Immediately before `app.Run();` in the existing `Program.cs` insert:

   ```csharp
   app.MapNeoLawDirectory();
   ```

3. Keep `builder.WebHost.UseUrls("http://127.0.0.1:8765");` as before. Do **not** open the loopback connector to the LAN. The prototype endpoints have **no login** and can disclose confidential contact or matter information to processes on the local computer.
4. Start `NeoLaw.ClioConnector` with F5. In a browser on the same PC, check:
   - `http://127.0.0.1:8765/directory/health`
   - `http://127.0.0.1:8765/directory/contacts?q=sm` (use a harmless two-character term; returns at most 12 contacts). Do not share its unredacted output.
5. These endpoints read **PostgreSQL only**; no Clio OAuth reauthorization is required to search already imported records.

### IMPORTANT: make the matter source payload complete

Your current stored `clio_source.matters` JSON came from the initial default-field import. That JSON did **not** contain the full client associations required by the matter lookup. In `/clio/import`, beside the `contactFields` string, add:

```csharp
string matterFields =
    "id,etag,display_number,description,status," +
    "client{id,name},responsible_attorney{id,name}," +
    "created_at,updated_at";
```

Then modify the existing URL-selection block after the base URL construction:

```csharp
if (entity.Endpoint == "contacts")
    url += "&fields=" + Uri.EscapeDataString(contactFields);
else if (entity.Endpoint == "matters")
    url += "&fields=" + Uri.EscapeDataString(matterFields);
```

Restart connector, authorize again via `/clio/connect`, and run the existing **POST** `/clio/import` once. It upserts only the existing `clio_source` tables; Migration 002's history triggers should capture expanded matter versions. No canonical client or financial records are created.

After import, verify in pgAdmin:

```sql
SELECT count(*) AS matters_with_client_id
FROM clio_source.matters
WHERE payload->'client'->>'id' IS NOT NULL;

SELECT entity_type, capture_reason, count(*) AS versions
FROM clio_source.record_versions
GROUP BY entity_type, capture_reason
ORDER BY entity_type, capture_reason;
```

Your prior inventory found **14 matters with no client association**. Consequently the expected linked matter count is around **1,674**, provided Clio's current records and access rights haven't changed. We deliberately do not force a matter selection in POS.

## 2. WPF client: use the included project for a side-by-side test

1. Open `NeoLaw.MetroShell.csproj` from this folder in Visual Studio 2026. Set it as startup project.
2. Start `NeoLaw.ClioConnector` first. Both must run **on the same development machine** for `http://127.0.0.1:8765` to be reachable.
3. Start the Metro WPF shell in a second Visual Studio instance (or launch its built EXE while connector is running).
4. In **Receipts**, enter at least two letters in **Client**. Suggestions are populated from PostgreSQL through the connector. Select the actual client. Focus advances to **Matter (optional)**; click/type there to retrieve that client's staged matters.
5. For a client-only draft, leave Matter blank. **Post & Print remains disabled.** No receipt is saved.

If you already integrated v3 into your main `NeoLaw.POS` project, **do not overwrite it**. Compare these files or integrate their changes carefully; this ZIP uses v3's standalone namespace `NeoLaw.MetroShell`.

## 3. Boundaries and next work

- **Read-only lookup**: Clio isn't queried for every keystroke. The API reads your locally staged contact/matter JSON.
- **Development only**: `/directory/*` has no authentication, authorization, auditing, or rate limiting. It is safe only for an isolated, loopback development test with trusted local users. Before LAN deployment we must enforce authentication and row access.
- **No financial posting**: receipt amount and tender controls are still demonstrative. Their totals are not accounting-validated and should not be used for real funds.
- **Matter semantics**: a matter is an engagement, which may contain several proceedings. This selector does not enforce one-court-case-per-matter.
- **Clio user-name caveat**: current responsible-attorney names may reflect reassigned Clio user identities; do not treat them as an immutable historical identity.
- **Next slice**: build a canonical verified `parties`/`engagements` directory and map source IDs, then move WPF to an authenticated NeoLaw API. Keep Clio source data versioned.

**Validation:** WPF XAML was XML-parsed in the generation environment; a Windows .NET 10 WPF build and live database run were not available here. Compile/run in Visual Studio before considering any reuse.
