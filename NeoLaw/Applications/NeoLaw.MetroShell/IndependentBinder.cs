using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace NeoLaw.MetroShell;

internal sealed record DailyDepositLink(int LineNo, long GroupId, DateOnly DepositDate, string Fund)
{
    public string Label => $"{(Fund == "Trust" ? "TD" : "OD")}-{GroupId:000000}";
}
internal sealed record DailyBinderReceipt(long ReceiptId, string Fund, PostedReceiptDocument Receipt, DailyDepositLink[] DepositLinks);
internal sealed record DailyBinderSnapshot(int SchemaVersion, string DocumentType, string ActivitySheetPolicy, DailyBinderReceipt[] Receipts);
internal sealed record DailyBinderPreview(long? PacketId, DailyBinderSnapshot Snapshot, string SnapshotHash, DateTimeOffset ObservedAt, bool TestOnly);
internal sealed record DailyBinderIssue(long IssuanceId, long PacketId, Guid RequestKey, string DocumentType, long RevisionNo, long IssuanceNo,
    DailyBinderSnapshot Snapshot, string SnapshotHash, string PrinterName, long StaffId, long SessionId, string StaffName, DateTimeOffset IssuedAt,
    string Outcome, string? OutcomeDetail, bool Replayed, bool TestOnly);
internal sealed record DailyBinderPending(long StaffId, Guid RequestKey, long? PacketId, string ExpectedHash, string PrinterName,
    string Stage, string? Outcome = null, string? Detail = null);
internal sealed record DailyBinderQueueItem([property: JsonPropertyName("receipt_id")] long ReceiptId,
    [property: JsonPropertyName("receipt_number")] long ReceiptNumber, [property: JsonPropertyName("queue_status")] string QueueStatus);
internal sealed record DailyBinderQueue(bool TestOnly, int OutstandingCount, int ReadyCount, int WaitingCount, int PendingIssuanceCount, DailyBinderQueueItem[] Items);
internal sealed record DailyBinderHistoryItem([property: JsonPropertyName("packet_id")] long PacketId,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt, [property: JsonPropertyName("receipt_count")] int ReceiptCount,
    [property: JsonPropertyName("issuance_count")] int IssuanceCount, [property: JsonPropertyName("pending_count")] int PendingCount,
    [property: JsonPropertyName("latest_outcome")] string LatestOutcome)
{
    public string Label => $"BP-{PacketId:000000} · {CreatedAt.ToLocalTime():MM/dd/yyyy HH:mm} · {ReceiptCount} receipts · {LatestOutcome.Replace('_', ' ')}";
}
internal sealed record DailyBinderHistory(bool TestOnly, DailyBinderHistoryItem[] Items);
internal sealed record DailyBinderPrintResult(string Message, bool Submitted);

// Uses the existing deposit document session.lock; independent and legacy recovery markers
// are distinct, mutually exclusive for new printing, and never automatically spool on recovery.
internal sealed class IndependentBinderIssuance : IDisposable
{
    internal const string Type = "daily_binder_packet";
    private const string Root = "/pos/binder";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly HttpClient Http = new(TickXLogin.CreateProtectedHandler()) { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(60) };
    private readonly ControlledDepositIssuance lease;
    private readonly long staffId;
    private readonly string path;
    internal IndependentBinderIssuance()
    {
        if (!TickXLogin.DraftScope.StartsWith("staff:", StringComparison.Ordinal) || !long.TryParse(TickXLogin.DraftScope[6..], out var id) || id <= 0)
            throw new InvalidOperationException("Invalid staff scope.");
        staffId = id;
        path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell", "TestDocumentIssuance", $"staff-{id}", "daily-binder-pending.json");
        lease = new ControlledDepositIssuance();
    }
    public void Dispose() => lease.Dispose();
    internal bool HasPending => File.Exists(path);
    internal bool HasLegacyPending => lease.HasPending;
    internal bool CanPrint => lease.CanPrintType(ControlledDepositIssuance.BinderType) && TickXLogin.Current is { } a && a.StaffId == staffId;
    private void RequireActor() { if (!CanPrint) throw new InvalidOperationException("Authenticate as the original operator with receipt and deposit printing permissions."); }
    private static bool HashValid(string? s) => s is { Length: 64 } && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    internal async Task<DailyBinderQueue> Queue()
    {
        RequireActor(); return await ReadQueue();
    }
    // Passive KPI read: does not acquire the controlled print lease or create a recovery marker.
    internal static async Task<DailyBinderQueue> ReadQueue(System.Threading.CancellationToken ct = default)
    {
        var q = await Http.GetFromJsonAsync<DailyBinderQueue>(Root + "/queue", Json, ct);
        return ValidateQueue(q);
    }
    // Background polling must not use the financial transport or throw for ordinary outages.
    internal static async Task<DailyBinderQueue?> ReadPassiveQueue(System.Threading.CancellationToken ct)
    {
        var q = await TickXLogin.ReadPassiveBinderQueueAsync<DailyBinderQueue>(ct);
        return q is null ? null : ValidateQueue(q);
    }
    private static DailyBinderQueue ValidateQueue(DailyBinderQueue? q)
    {
        if (q is null || !q.TestOnly || q.Items is null || q.OutstandingCount != q.Items.Length || q.ReadyCount != q.Items.Count(x => x.QueueStatus == "ready") || q.WaitingCount != q.OutstandingCount - q.ReadyCount || q.PendingIssuanceCount < 0 || q.Items.Any(x => x.ReceiptId <= 0 || x.ReceiptNumber <= 0 || x.QueueStatus is not ("ready" or "awaiting_deposit" or "review_fund")) || q.Items.Select(x => x.ReceiptId).Distinct().Count() != q.Items.Length)
            throw new InvalidDataException("Invalid binder queue response.");
        return q;
    }
    internal async Task<DailyBinderHistoryItem[]> History(long? before = null)
    {
        RequireActor(); var h = await Http.GetFromJsonAsync<DailyBinderHistory>(Root + "/history" + (before.HasValue ? $"?before={before.Value}" : ""), Json);
        if (h is null || !h.TestOnly || h.Items is null || h.Items.Any(x => x.PacketId <= 0 || x.CreatedAt == default || x.ReceiptCount <= 0 || x.IssuanceCount <= 0 || x.PendingCount < 0 || x.PendingCount > x.IssuanceCount || x.LatestOutcome is not ("pending" or "submitted" or "unknown" or "failed" or "not_submitted")) || h.Items.Select(x => x.PacketId).Distinct().Count() != h.Items.Length)
            throw new InvalidDataException("Invalid binder history response.");
        return h.Items;
    }
    internal async Task<DailyBinderPreview?> Preview(long? packet)
    {
        RequireActor(); using var response = await Http.GetAsync(Root + "/preview" + (packet.HasValue ? $"?packetId={packet.Value}" : ""));
        if (response.StatusCode == HttpStatusCode.NotFound && packet is null) return null;
        response.EnsureSuccessStatusCode(); var p = await response.Content.ReadFromJsonAsync<DailyBinderPreview>(Json);
        if (p is null || !p.TestOnly || p.PacketId != packet || !HashValid(p.SnapshotHash) || p.ObservedAt == default) throw new InvalidDataException("Invalid binder preview.");
        IndependentBinderRenderer.Validate(p.Snapshot, p.ObservedAt); return p;
    }
    private void Save(DailyBinderPending p)
    {
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { JsonSerializer.Serialize(f, p, Json); f.Flush(true); } File.Move(tmp, path, true); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    private DailyBinderPending Read()
    {
        var p = JsonSerializer.Deserialize<DailyBinderPending>(File.ReadAllText(path), Json);
        if (p is null || p.StaffId != staffId || p.RequestKey == Guid.Empty || p.PacketId is <= 0 || !HashValid(p.ExpectedHash) || string.IsNullOrWhiteSpace(p.PrinterName) || p.Stage is not ("request" or "spooling" or "outcome") || (p.Stage == "outcome" && (p.Outcome is not ("submitted" or "unknown" or "not_submitted" or "failed") || p.Detail is null)))
            throw new InvalidDataException("Invalid independent binder recovery marker; administrator review required.");
        return p;
    }
    private DailyBinderIssue Validate(DailyBinderIssue? i, DailyBinderPending p)
    {
        if (i is null || !i.TestOnly || i.DocumentType != Type || i.RevisionNo != 1 || i.StaffId != staffId || i.RequestKey != p.RequestKey || i.PacketId <= 0 || (p.PacketId.HasValue ? i.PacketId != p.PacketId || i.IssuanceNo < 2 : i.IssuanceNo != 1) || i.SnapshotHash != p.ExpectedHash || i.PrinterName != p.PrinterName || i.IssuanceId <= 0 || i.SessionId <= 0 || string.IsNullOrWhiteSpace(i.StaffName) || i.IssuedAt == default || i.Outcome is not ("pending" or "submitted" or "unknown" or "not_submitted" or "failed"))
            throw new InvalidDataException("Binder issuance identity mismatch; recovery retained.");
        IndependentBinderRenderer.Validate(i.Snapshot, i.IssuedAt); return i;
    }
    private static string KeyPath(DailyBinderPending p) => $"{Root}/issuances/by-key/{p.RequestKey:D}";
    private async Task<DailyBinderIssue?> Lookup(DailyBinderPending p)
    {
        RequireActor(); using var r = await Http.GetAsync(KeyPath(p));
        if (r.StatusCode == HttpStatusCode.NotFound) return null;
        r.EnsureSuccessStatusCode(); return Validate(await r.Content.ReadFromJsonAsync<DailyBinderIssue>(Json), p);
    }
    private async Task<DailyBinderIssue?> Issue(DailyBinderPending p, bool fresh)
    {
        RequireActor(); using var r = await Http.PostAsJsonAsync(Root + "/issue", new { p.RequestKey, p.PacketId, p.ExpectedHash, p.PrinterName }, Json);
        if (r.StatusCode == HttpStatusCode.Conflict)
        {
            using var error = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            if (error.RootElement.TryGetProperty("detail", out var d) && (d.GetString() == "Document changed; refresh and review." || (fresh && d.GetString() == "Resolve pending issuance before reprinting.")))
            { File.Delete(path); return null; }
        }
        if (fresh && (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound))
        { File.Delete(path); throw new InvalidOperationException($"Binder issuance rejected (HTTP {(int)r.StatusCode}); no print submitted."); }
        r.EnsureSuccessStatusCode(); return Validate(await r.Content.ReadFromJsonAsync<DailyBinderIssue>(Json), p);
    }
    private async Task<DailyBinderPrintResult> Finish(DailyBinderPending p, DailyBinderIssue i)
    {
        RequireActor();
        if (i.Outcome == "pending")
        {
            using var r = await Http.PostAsJsonAsync(KeyPath(p) + "/outcome", new { p.Outcome, p.Detail }, Json);
            r.EnsureSuccessStatusCode(); i = Validate(await r.Content.ReadFromJsonAsync<DailyBinderIssue>(Json), p);
        }
        if (i.Outcome == "pending" || (p.Stage == "outcome" && (i.Outcome != p.Outcome || i.OutcomeDetail != p.Detail))) throw new InvalidDataException("Outcome mismatch; administrator review required.");
        File.Delete(path); return new DailyBinderPrintResult($"BP-{i.PacketId:000000} · ISS-{i.IssuanceNo:000}: {i.Outcome.Replace('_', ' ')}. Physical delivery not confirmed.", i.Outcome == "submitted");
    }
    internal async Task<DailyBinderPrintResult> Print(DailyBinderPreview preview, string printer, Func<DailyBinderIssue, Task<Action>> prepare)
    {
        RequireActor(); if (HasPending || HasLegacyPending) throw new InvalidOperationException("Recover previous document issuance first.");
        if (!preview.TestOnly || !HashValid(preview.SnapshotHash)) throw new InvalidDataException("Invalid binder preview.");
        IndependentBinderRenderer.Validate(preview.Snapshot, preview.ObservedAt);
        var p = new DailyBinderPending(staffId, Guid.NewGuid(), preview.PacketId, preview.SnapshotHash, printer, "request");
        Save(p); var i = await Issue(p, true);
        if (i is null) return new DailyBinderPrintResult("Binder changed or prior issuance pending. No new issuance created; refresh and review.", false);
        if (i.Replayed || i.Outcome != "pending") throw new InvalidOperationException("Existing issuance recovered unexpectedly; no print submitted.");
        Action spool;
        try { RequireActor(); spool = await prepare(i); RequireActor(); }
        catch (Exception) { p = p with { Stage = "outcome", Outcome = "not_submitted", Detail = "Document rendering or printer validation failed before spool call." }; Save(p); return await Finish(p, i); }
        p = p with { Stage = "spooling" }; Save(p);
        try { spool(); p = p with { Stage = "outcome", Outcome = "submitted", Detail = "PrintDocument returned; physical delivery not confirmed." }; }
        catch (Exception) { p = p with { Stage = "outcome", Outcome = "unknown", Detail = "PrintDocument threw; spool acceptance not confirmed." }; }
        Save(p); return await Finish(p, i);
    }
    internal async Task<string> Recover()
    {
        RequireActor(); var p = Read(); var i = await Lookup(p);
        if (i is null)
        {
            if (p.Stage != "request") throw new InvalidDataException("Committed issuance missing; administrator review required.");
            i = await Issue(p, false); if (i is null) return "Stale issuance rejected; no print submitted.";
        }
        if (i.Outcome != "pending" && p.Stage != "outcome") { File.Delete(path); return $"Recovered BP-{i.PacketId:000000} ISS-{i.IssuanceNo:000}: {i.Outcome}. No print repeated."; }
        if (p.Stage != "outcome")
        {
            p = p.Stage == "spooling" ? p with { Stage = "outcome", Outcome = "unknown", Detail = "Interrupted around spool submission; delivery unknown. No automatic reprint." }
                : p with { Stage = "outcome", Outcome = "not_submitted", Detail = "Recovered before spool attempt; no print submitted." };
            Save(p);
        }
        return (await Finish(p, i)).Message;
    }
}
