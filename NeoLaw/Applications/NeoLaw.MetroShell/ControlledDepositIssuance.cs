using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Printing;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace NeoLaw.MetroShell;

internal sealed record DocumentSnapshot(int SchemaVersion, string DocumentType, DepositDocument Document, CorrectionDepositReview CorrectionReview,
    DocumentSnapshot? Itemization = null, PostedReceiptDocument[]? Receipts = null, string? ActivitySheetPolicy = null)
{
    internal DocumentSnapshot DepositSnapshot => DocumentType == ControlledDepositIssuance.BinderType
        ? Itemization ?? throw new InvalidDataException("Packet itemization missing.") : this;
}
internal sealed record DocumentPreview(DocumentSnapshot Snapshot, string SnapshotHash, DateTimeOffset ObservedAt, bool TestOnly);
internal sealed record DocumentIssue(long IssuanceId, Guid RequestKey, long GroupId, string DocumentType, long RevisionNo, long IssuanceNo,
    DocumentSnapshot Snapshot, string SnapshotHash, string PrinterName, long StaffId, string StaffName, long SessionId, DateTimeOffset IssuedAt,
    string Outcome, string? OutcomeDetail, bool Replayed, bool TestOnly);
internal sealed record PendingDocumentIssue(long StaffId, Guid RequestKey, long GroupId, string ExpectedHash, string PrinterName,
    string Stage, string? Outcome = null, string? Detail = null, string? DocumentType = null);

// Local marker is a recovery aid, not the authoritative audit record. Never auto-spool on recovery.
internal sealed class ControlledDepositIssuance : IDisposable
{
    internal const string ItemizationType = "deposit_itemization", BinderType = "binder_packet";
    private static string Route(string type) => type switch
    {
        ItemizationType => "itemization",
        BinderType => "binder-packet",
        _ => throw new InvalidDataException("Unsupported controlled document type.")
    };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly HttpClient Http = new(TickXLogin.CreateProtectedHandler()) { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(45) };
    private static string BaseRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell");
    private readonly long staffId;
    private readonly string path;
    private readonly FileStream lease;
    internal ControlledDepositIssuance()
    {
        if (!TickXLogin.DraftScope.StartsWith("staff:", StringComparison.Ordinal) || !long.TryParse(TickXLogin.DraftScope[6..], out var id) || id <= 0)
            throw new InvalidOperationException("Invalid issuance staff scope.");
        staffId = id;
        var folder = Path.Combine(BaseRoot, "TestDocumentIssuance", $"staff-{staffId}");
        Directory.CreateDirectory(folder); path = Path.Combine(folder, "pending.json");
        lease = new FileStream(Path.Combine(folder, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    public void Dispose() => lease.Dispose();
    internal bool CanPrint => TickXLogin.Current is { } a && a.StaffId == staffId && a.Permissions.Contains("deposit.read") && a.Permissions.Contains("deposit.print");
    internal bool HasPending => File.Exists(path);
    internal bool HasIndependentPending => File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "daily-binder-pending.json"));
    internal bool CanPrintType(string type) => CanPrint && (type == ItemizationType ||
        (type == BinderType && TickXLogin.Current is { } a && a.Permissions.Contains("receipt.read")));
    private void RequireActor(string type) { if (!CanPrintType(type)) throw new InvalidOperationException("Authenticate as the original operator with the required document permissions."); }
    private static bool HashValid(string? s) => s is { Length: 64 } && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static void ValidateSnapshot(DocumentSnapshot s, long group, string type, DateTimeOffset observedAt)
    {
        if (s is null || s.SchemaVersion != 1 || s.DocumentType != type || observedAt == default)
            throw new InvalidDataException("Invalid server document snapshot.");
        var d = s.DepositSnapshot;
        if (d.SchemaVersion != 1 || d.DocumentType != ItemizationType || d.Document is null || d.CorrectionReview is null ||
            d.Document.GroupId != group || d.CorrectionReview.GroupId != group || d.CorrectionReview.RequestKey != d.Document.RequestKey)
            throw new InvalidDataException("Invalid server itemization snapshot.");
        d.Document.Validate(); DepositItemization.ValidateReview(d.Document, d.CorrectionReview);
        if (type == BinderType) BinderPacket.ValidateReceipts(s, observedAt);
        else if (type != ItemizationType) throw new InvalidDataException("Unsupported document type.");
    }
    internal async Task<DocumentPreview> Preview(long group, string type = ItemizationType)
    {
        RequireActor(type); var p = await Http.GetFromJsonAsync<DocumentPreview>($"/pos/deposits/{group}/{Route(type)}/preview", Json);
        if (p is null || !p.TestOnly || !HashValid(p.SnapshotHash) || p.ObservedAt == default) throw new InvalidDataException("Invalid preview response.");
        ValidateSnapshot(p.Snapshot, group, type, p.ObservedAt); return p;
    }
    internal static string ValidatePrinter(PrintDialog dialog)
    {
        var queue = dialog.PrintQueue ?? throw new InvalidOperationException("Select a printer."); queue.Refresh();
        string name = queue.FullName.Trim();
        string config = Path.Combine(BaseRoot, "controlled-printers.json");
        var approved = File.Exists(config) ? JsonSerializer.Deserialize<string[]>(File.ReadAllText(config), Json) : null;
        string driver = queue.QueueDriver?.Name ?? "";
        string description = name + " " + driver;
        if (approved is null || !approved.Contains(name, StringComparer.OrdinalIgnoreCase) || name.Length is < 1 or > 512 ||
            new[] { "pdf", "xps", "onenote", "fax", "print to file", "virtual" }.Any(x => description.Contains(x, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Printer not approved for controlled documents. Configure controlled-printers.json with its exact physical queue name.");
        var ticket = dialog.PrintTicket; var caps = queue.GetPrintCapabilities(ticket); var area = caps.PageImageableArea;
        double w = ticket.PageMediaSize?.Width ?? caps.OrientedPageMediaWidth ?? 0, h = ticket.PageMediaSize?.Height ?? caps.OrientedPageMediaHeight ?? 0;
        if (Math.Abs(w - 816) > 5 || Math.Abs(h - 1056) > 5 || area == null || area.OriginWidth > 48 || area.OriginHeight > 48 || area.OriginWidth + area.ExtentWidth < 768 || area.OriginHeight + area.ExtentHeight < 1008 ||
            ticket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape or PageOrientation.ReversePortrait ||
            ticket.Duplexing is Duplexing.TwoSidedLongEdge or Duplexing.TwoSidedShortEdge || (ticket.CopyCount ?? 1) != 1 || (ticket.PageScalingFactor ?? 100) != 100 || dialog.PageRangeSelection != PageRangeSelection.AllPages)
            throw new InvalidOperationException("Select portrait US Letter, single-sided, one copy, all pages, actual size and margins at most 0.5 inch.");
        return name;
    }
    private void Save(PendingDocumentIssue p)
    {
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { JsonSerializer.Serialize(f, p, Json); f.Flush(true); } File.Move(tmp, path, true); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    private PendingDocumentIssue Read()
    {
        var p = JsonSerializer.Deserialize<PendingDocumentIssue>(File.ReadAllText(path), Json);
        // Markers from v1 did not store a type; only itemization existed then.
        if (p is not null && p.DocumentType is null) p = p with { DocumentType = ItemizationType };
        if (p is null || p.DocumentType is not (ItemizationType or BinderType) || p.StaffId != staffId || p.RequestKey == Guid.Empty || p.GroupId <= 0 || !HashValid(p.ExpectedHash) || string.IsNullOrWhiteSpace(p.PrinterName) ||
            p.Stage is not ("request" or "spooling" or "outcome") || (p.Stage == "outcome" && (p.Outcome is not ("submitted" or "unknown" or "not_submitted" or "failed") || p.Detail is null)))
            throw new InvalidDataException("Invalid issuance recovery marker; administrator review required.");
        return p;
    }
    private DocumentIssue Validate(DocumentIssue? i, PendingDocumentIssue p)
    {
        if (i is null || !i.TestOnly || i.DocumentType != p.DocumentType || i.StaffId != staffId || i.RequestKey != p.RequestKey || i.GroupId != p.GroupId || i.SnapshotHash != p.ExpectedHash || i.PrinterName != p.PrinterName || i.IssuanceId <= 0 || i.RevisionNo <= 0 || i.IssuanceNo <= 0 || i.SessionId <= 0 || string.IsNullOrWhiteSpace(i.StaffName) || i.IssuedAt == default || i.Outcome is not ("pending" or "submitted" or "unknown" or "not_submitted" or "failed"))
            throw new InvalidDataException("Issuance identity mismatch; recovery retained.");
        ValidateSnapshot(i.Snapshot, p.GroupId, p.DocumentType!, i.IssuedAt); return i;
    }
    private static string KeyPath(PendingDocumentIssue p) => $"/pos/document-issuances/by-key/{p.RequestKey:D}";
    private async Task<DocumentIssue?> Lookup(PendingDocumentIssue p)
    {
        RequireActor(p.DocumentType!); using var r = await Http.GetAsync(KeyPath(p));
        if (r.StatusCode == HttpStatusCode.NotFound) return null;
        r.EnsureSuccessStatusCode(); return Validate(await r.Content.ReadFromJsonAsync<DocumentIssue>(Json), p);
    }
    private async Task<DocumentIssue?> Issue(PendingDocumentIssue p, bool fresh)
    {
        RequireActor(p.DocumentType!); using var r = await Http.PostAsJsonAsync($"/pos/deposits/{p.GroupId}/{Route(p.DocumentType!)}/issue", new { p.RequestKey, p.ExpectedHash, p.PrinterName }, Json);
        if (r.StatusCode == HttpStatusCode.Conflict)
        {
            // Only the exact server stale-preview rejection is conclusive. Payload conflicts retain marker.
            using var error = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            if (error.RootElement.TryGetProperty("detail", out var d) && d.GetString() == "Document changed; refresh and review.") { File.Delete(path); return null; }
        }
        if (fresh && (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound))
        { File.Delete(path); throw new InvalidOperationException($"Issuance rejected (HTTP {(int)r.StatusCode}); no print submitted."); }
        r.EnsureSuccessStatusCode(); return Validate(await r.Content.ReadFromJsonAsync<DocumentIssue>(Json), p);
    }
    private async Task<string> Finish(PendingDocumentIssue p, DocumentIssue i)
    {
        RequireActor(p.DocumentType!);
        if (i.Outcome == "pending")
        {
            using var r = await Http.PostAsJsonAsync(KeyPath(p) + "/outcome", new { p.Outcome, p.Detail }, Json);
            r.EnsureSuccessStatusCode(); i = Validate(await r.Content.ReadFromJsonAsync<DocumentIssue>(Json), p);
        }
        if (i.Outcome == "pending" || (p.Stage == "outcome" && (i.Outcome != p.Outcome || i.OutcomeDetail != p.Detail))) throw new InvalidDataException("Outcome mismatch; administrator review required.");
        File.Delete(path); return $"{i.DocumentType} · REV-{i.RevisionNo:000} · ISS-{i.IssuanceNo:000}: {i.Outcome.Replace('_', ' ')}. Physical delivery not confirmed.";
    }
    internal async Task<string> Print(DocumentPreview preview, string printer, Func<DocumentIssue, Action> prepare)
    {
        string type = preview.Snapshot.DocumentType;
        RequireActor(type); if (HasIndependentPending) throw new InvalidOperationException("Recover independent binder issuance from Print Binder first."); if (HasPending) throw new InvalidOperationException("Recover previous issuance first.");
        if (!preview.TestOnly || !HashValid(preview.SnapshotHash)) throw new InvalidDataException("Invalid preview.");
        long group = preview.Snapshot.DepositSnapshot.Document.GroupId;
        ValidateSnapshot(preview.Snapshot, group, type, preview.ObservedAt);
        var p = new PendingDocumentIssue(staffId, Guid.NewGuid(), group, preview.SnapshotHash, printer, "request", DocumentType: type);
        Save(p); var i = await Issue(p, true);
        if (i is null) return "Document changed; no issuance created. Review and print again.";
        if (i.Replayed || i.Outcome != "pending") throw new InvalidOperationException("Existing issuance recovered unexpectedly; no print submitted.");
        Action spool;
        try { RequireActor(p.DocumentType!); spool = prepare(i); RequireActor(p.DocumentType!); }
        catch (Exception) { p = p with { Stage = "outcome", Outcome = "not_submitted", Detail = "Document rendering or printer validation failed before spool call." }; Save(p); return await Finish(p, i); }
        // Persist before calling the external spooler. A crash here is conservatively unknown.
        p = p with { Stage = "spooling" }; Save(p);
        try { spool(); p = p with { Stage = "outcome", Outcome = "submitted", Detail = "PrintDocument returned; physical delivery not confirmed." }; }
        catch (Exception) { p = p with { Stage = "outcome", Outcome = "unknown", Detail = "PrintDocument threw; spool acceptance not confirmed." }; }
        Save(p); return await Finish(p, i);
    }
    internal async Task<string> Recover()
    {
        var p = Read(); RequireActor(p.DocumentType!); var i = await Lookup(p);
        if (i is null)
        {
            if (p.Stage != "request") throw new InvalidDataException("Committed issuance missing; administrator review required.");
            // A 404 alone cannot prove an in-flight issue did not commit. Exact retry serializes with it.
            i = await Issue(p, false); if (i is null) return "Stale issuance rejected; no print submitted.";
        }
        if (i.Outcome != "pending" && p.Stage != "outcome") { File.Delete(path); return $"Recovered {i.DocumentType} ISS-{i.IssuanceNo:000}: {i.Outcome}. No print repeated."; }
        if (p.Stage != "outcome")
        {
            p = p.Stage == "spooling" ? p with { Stage = "outcome", Outcome = "unknown", Detail = "Interrupted around spool submission; delivery unknown. No automatic reprint." }
                : p with { Stage = "outcome", Outcome = "not_submitted", Detail = "Recovered before spool attempt; no print submitted." };
            Save(p);
        }
        return await Finish(p, i);
    }
}
