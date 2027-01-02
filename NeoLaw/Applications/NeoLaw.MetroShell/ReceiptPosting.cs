using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;

namespace NeoLaw.MetroShell;

public partial class MainWindow
{
    // Test-only bridge. No printing or payment processing happens here.
    private sealed record PostingHealth(int SchemaVersion, string Service, string Capability, string Status, bool TestOnly);
    private sealed record PostingReply(Guid Key, string Status, long? ReceiptId, long? ReceiptNumber, bool TestOnly);
    private sealed record PostingRequest(Guid Key, string Owner, JsonElement ExpectedSnapshot);
    private sealed record PendingPosting(int Version, Guid Key, string Owner, string Fingerprint);
    private static readonly HttpClient PostingHttp = new(TickXLogin.CreateProtectedHandler())
    {
        BaseAddress = new Uri("http://127.0.0.1:8765"),
        Timeout = TimeSpan.FromSeconds(35)
    };
    private static string PostingFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell", "TestPosting");
    private static string PendingPath => Path.Combine(PostingFolder, "pending.json");
    private FileStream? _postingLease;
    private bool _postingReady, _postingHealthBusy, _postingInitialized, _postingBusy;
    private long _nextPostingHealthPoll;
    private int _postingHealthFailures;
    private PendingPosting? _pendingPosting;
    private long? _lastConfirmedReceiptNumber;

    private async Task<bool> InitializePostingAsync()
    {
        _draftTransition = true;
        IsEnabled = false;
        try
        {
            Directory.CreateDirectory(PostingFolder);
            // A second upgraded MetroShell instance for this Windows user must not edit or post.
            _postingLease = new FileStream(Path.Combine(PostingFolder, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (File.Exists(PendingPath))
            {
                _pendingPosting = JsonSerializer.Deserialize<PendingPosting>(File.ReadAllText(PendingPath), DraftJson);
                if (_pendingPosting is null || _pendingPosting.Version != 1 || _pendingPosting.Key == Guid.Empty ||
                    _pendingPosting.Owner != DraftOwner || _pendingPosting.Fingerprint is not { Length: 64 })
                    throw new InvalidOperationException("Invalid pending posting record.");
                if (!await ResolvePendingPostingAsync(null)) { CloseWithPendingPosting(); return false; }
            }
            _postingInitialized = true;
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Posting initialization: " + ex.GetType().Name);
            ShowMetroMessage("Posting recovery unavailable", "Cannot safely initialize the test POS. Close any other MetroShell instance and check the local recovery folder. Do not delete a pending record to bypass recovery.");
            CloseWithPendingPosting();
            return false;
        }
        finally { _draftTransition = false; IsEnabled = !_allowClose; }
    }

    private async Task PollPostingHealthAsync()
    {
        if (!_postingInitialized || _postingHealthBusy || _healthLifetime.IsCancellationRequested) return;
        if (!_serviceReady || !TickXLogin.ConnectorReachable)
        {
            _postingReady = false; _nextPostingHealthPoll = 0; _postingHealthFailures = 0;
            RefreshPostingControls(); return;
        }
        if (Environment.TickCount64 < _nextPostingHealthPoll) return;
        _postingHealthBusy = true;
        bool wasReady = _postingReady;
        try { _postingReady = await CheckPostingReadyAsync(); }
        catch (Exception ex) { _postingReady = false; System.Diagnostics.Debug.WriteLine("Unexpected posting health failure: " + ex.GetType().Name); }
        finally
        {
            _postingHealthBusy = false;
            _postingHealthFailures = _postingReady ? 0 : Math.Min(3, _postingHealthFailures + 1);
            // Timer already runs every five seconds. Only throttle unhealthy polling;
            // explicit preflight checks still query the connector immediately.
            _nextPostingHealthPoll = _postingReady ? 0 : Environment.TickCount64 +
                (_postingHealthFailures == 1 ? 5000L : _postingHealthFailures == 2 ? 10000L : 30000L);
            if (wasReady != _postingReady)
                System.Diagnostics.Debug.WriteLine(_postingReady ? "Posting readiness restored." : "Posting readiness unavailable.");
            if (!_healthLifetime.IsCancellationRequested) RefreshPostingControls();
        }
    }

    private static async Task<bool> CheckPostingReadyAsync()
    {
        var health = await TickXLogin.ReadPostingHealthAsync<PostingHealth>();
        return health is { SchemaVersion: 1, Service: "clio-connector", Capability: "receipt-posting", Status: "ready", TestOnly: true };
    }

    private void RefreshPostingControls()
    {
        if (PostReceiptButton is null) return;
        bool ready = !_allowClose && _postingInitialized && _postingReady && _serviceReady && TickXLogin.ConnectorReachable && !_postingBusy && !_draftTransition && _pendingPosting is null && _draftOperationError is null;
        PostReceiptButton.IsEnabled = ready && ValidateReceiptDraft() is null;
        PostReceiptButton.ToolTip = _pendingPosting is not null ? "Verify the preceding receipt before continuing." :
            _postingBusy ? "Posting is underway." : !_serviceReady || !_postingReady ? "Financial service unavailable. Check test posting readiness." :
            _draftTransition ? "Draft operation underway." : _draftOperationError is not null ? "Resolve the draft error before posting." :
            !_postingInitialized ? "Posting recovery is not initialized." : ValidateReceiptDraft() ?? "Post to test database and open print preview.";
        if (_postingBusy || _pendingPosting is not null)
        {
            DraftNumberText.Text = _pendingPosting is null ? "SAVING FOR POST" : "POSTING / VERIFYING";
            DraftNumberText.Foreground = MakeBrush("#E6CAA0");
            DraftNumberText.ToolTip = "Do not enter another receipt until this posting is resolved.";
        }
        else if (!_selectedClientId.HasValue && _lastConfirmedReceiptNumber.HasValue)
        {
            DraftNumberText.Text = $"{_lastConfirmedReceiptNumber:000000} · POSTED";
            DraftNumberText.Foreground = MakeBrush("#83D9A6");
            DraftNumberText.ToolTip = "Last confirmed test receipt. Use receipt history to reprint.";
        }
    }

    // Canonicalize object order and numeric scale so PostgreSQL jsonb round-trips
    // do not change the fingerprint. Arrays remain ordered. No client data is written locally.
    private static string SnapshotFingerprint(JsonElement snapshot)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteCanonical(writer, snapshot);
            writer.Flush();
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                { writer.WritePropertyName(prop.Name); WriteCanonical(writer, prop.Value); }
                writer.WriteEndObject(); break;
            case JsonValueKind.Array:
                writer.WriteStartArray(); foreach (var item in value.EnumerateArray()) WriteCanonical(writer, item); writer.WriteEndArray(); break;
            case JsonValueKind.Number:
                writer.WriteRawValue(value.GetDecimal().ToString("G29", CultureInfo.InvariantCulture)); break;
            case JsonValueKind.String: writer.WriteStringValue(value.GetString()); break;
            default: value.WriteTo(writer); break;
        }
    }

    private void PersistPending(PendingPosting pending)
    {
        // Flush and atomically publish before sending any request. Never overwrite a pending key.
        string temp = Path.Combine(PostingFolder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, pending, DraftJson);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, PendingPath);
            _pendingPosting = pending;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private void RemovePending()
    {
        File.Delete(PendingPath);
        _pendingPosting = null;
    }

    private void CloseWithPendingPosting()
    {
        _allowClose = true;
        _draftTimer.Stop();
        // No autosave/discard of a potentially posted draft on exit.
        Dispatcher.BeginInvoke(new Action(Close));
    }

    private async void PostReceipt_Click(object sender, RoutedEventArgs e)
    {
        if (!_postingInitialized || _postingBusy || _draftTransition || _pendingPosting is not null || _draftOperationError is not null) return;
        // Flush any focus-based currency formatting before validation and capture.
        PostReceiptButton.Focus();
        UpdateAllocationSummary();
        var error = ValidateReceiptDraft();
        if (error is not null) { ShowMetroMessage("Receipt incomplete", error); return; }
        _postingBusy = true; _draftTransition = true; IsEnabled = false;
        _clientSearch?.Cancel(); _matterSearch?.Cancel();
        ClientPopup.IsOpen = MatterPopup.IsOpen = AllocationListPopup.IsOpen = InstrumentListPopup.IsOpen = false;
        RefreshPostingControls();
        bool requestStarted = false;
        try
        {
            if (!await CheckPostingReadyAsync())
            { _postingReady = false; ShowMetroMessage("Test posting unavailable", "No posting was attempted. Restore test posting readiness and retry."); return; }
            // Force a PUT even if the last autosave was unchanged. Wait for any in-flight autosave.
            await SaveDraftAsync(force: true);
            if (!_draftKey.HasValue || !_draftNumber.HasValue || _lastSavedJson is null) throw new InvalidOperationException("Draft not confirmed.");
            using var doc = JsonDocument.Parse(_lastSavedJson);
            var expected = doc.RootElement.Clone();
            if (SnapshotFingerprint(expected) != SnapshotFingerprint(JsonSerializer.SerializeToElement(CaptureDraft(), DraftJson)))
                throw new InvalidOperationException("Draft changed during final save.");
            PersistPending(new PendingPosting(1, _draftKey.Value, DraftOwner, SnapshotFingerprint(expected)));
            // A known rejection on the FIRST response may unlock this draft. Any ambiguous
            // attempt (including restart) is resolved only by same-key retry or confirmation.
            requestStarted = true;
            var result = await SubmitPostingAsync(_pendingPosting!, expected, allowDefiniteRejection: true);
            if (result == PostingAttempt.Rejected) return;
            if (result == PostingAttempt.Confirmed) return;
            if (!await ResolvePendingPostingAsync(expected)) CloseWithPendingPosting();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("POS post: " + ex.GetType().Name);
            if (_pendingPosting is not null || File.Exists(PendingPath))
            {
                ShowMetroMessage("Posting unresolved", "The recovery record has been retained. Reopen POS to verify the same draft; do not create another receipt.");
                CloseWithPendingPosting();
            }
            else if (!requestStarted)
            {
                ReportDraftFailure(ex);
                ShowMetroMessage("Receipt not submitted", "The final draft or recovery record could not be confirmed. No posting request was sent. Your entries have been retained.");
            }
            else
            {
                ShowMetroMessage("Posting workflow interrupted", "A posting request was sent. Review the confirmed receipt or draft status before continuing.");
                CloseWithPendingPosting();
            }
        }
        finally
        {
            _postingBusy = false; _draftTransition = false; IsEnabled = !_allowClose;
            RefreshDraftState(); RefreshPostingControls();
            if (!_allowClose && !_selectedClientId.HasValue) ClientInput.Focus();
            var previewNumber = _receiptPreviewAfterPost;
            _receiptPreviewAfterPost = null;
            if (!_allowClose && previewNumber.HasValue) { _ = RefreshKpisAsync(); await OpenReceiptPreviewAsync(previewNumber.Value, false); }
        }
    }

    private enum PostingAttempt { Confirmed, Rejected, Uncertain }
    private async Task<PostingAttempt> SubmitPostingAsync(PendingPosting pending, JsonElement expected, bool allowDefiniteRejection)
    {
        try
        {
            using var response = await PostingHttp.PostAsJsonAsync("/pos/receipts/post", new PostingRequest(pending.Key, pending.Owner, expected));
            if (response.IsSuccessStatusCode)
            {
                var reply = await response.Content.ReadFromJsonAsync<PostingReply>();
                if (IsConfirmed(reply, pending)) { ConfirmPosting(reply!); return PostingAttempt.Confirmed; }
                return PostingAttempt.Uncertain;
            }
            if (allowDefiniteRejection && ((int)response.StatusCode is 400 or 403 or 409 or 422))
            {
                string detail = $"Posting rejected (HTTP {(int)response.StatusCode}). Review the draft or connector configuration.";
                try
                {
                    using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    if (problem.RootElement.ValueKind == JsonValueKind.Object && problem.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String)
                        detail = d.GetString() ?? detail;
                }
                catch (JsonException) { }
                // Verify it is still an open draft before allowing changes. A failed lookup is uncertain.
                var status = await LookupPostingAsync(pending);
                if (IsConfirmed(status, pending)) { ConfirmPosting(status!); return PostingAttempt.Confirmed; }
                if (status is { Status: "in_progress", TestOnly: true, ReceiptId: null, ReceiptNumber: null } && status.Key == pending.Key)
                {
                    RemovePending(); ShowMetroMessage("Receipt not posted", detail); return PostingAttempt.Rejected;
                }
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Posting request: " + ex.GetType().Name); }
        return PostingAttempt.Uncertain;
    }

    private static bool IsConfirmed(PostingReply? reply, PendingPosting pending) =>
        reply is { Status: "posted", TestOnly: true, ReceiptId: > 0, ReceiptNumber: > 0 } && reply.Key == pending.Key;

    private static async Task<PostingReply?> LookupPostingAsync(PendingPosting pending)
    {
        using var response = await DirectoryHttp.GetAsync($"/pos/receipts/by-draft/{pending.Key:D}?owner={Uri.EscapeDataString(pending.Owner)}");
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<PostingReply>();
    }

    private async Task<bool> ResolvePendingPostingAsync(JsonElement? original)
    {
        var pending = _pendingPosting ?? throw new InvalidOperationException("Missing recovery record.");
        while (true)
        {
            string message = "The posting outcome cannot yet be confirmed. Do not re-enter the payment.";
            try
            {
                var status = await LookupPostingAsync(pending);
                if (IsConfirmed(status, pending)) { ConfirmPosting(status!); return true; }
                if (status is { Status: "in_progress", TestOnly: true, ReceiptId: null, ReceiptNumber: null } && status.Key == pending.Key)
                {
                    if (!original.HasValue)
                    {
                        var rows = await DirectoryHttp.GetFromJsonAsync<List<SavedDraft>>("/pos/drafts?owner=" + Uri.EscapeDataString(pending.Owner));
                        var saved = rows?.SingleOrDefault(x => x.Key == pending.Key);
                        if (saved is not null && SnapshotFingerprint(saved.Snapshot) == pending.Fingerprint) original = saved.Snapshot;
                    }
                    if (original.HasValue && SnapshotFingerprint(original.Value) == pending.Fingerprint)
                    {
                        var retry = CreateMetroDialog("Verify test receipt", DialogText("The same draft is still open. Retry its exact saved snapshot? This cannot create a second receipt for that draft."), "Retry same draft", "Close POS", false);
                        if (retry.ShowDialog() != true) return false;
                        if (await CheckPostingReadyAsync() && await SubmitPostingAsync(pending, original.Value, false) == PostingAttempt.Confirmed) return true;
                        message = "The identical retry was not confirmed. The recovery record is retained.";
                    }
                    else message = "The original snapshot could not be verified. Do not edit or repost the draft. Administrator review is required.";
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Posting recovery: " + ex.GetType().Name); }
            var dialog = CreateMetroDialog("Posting verification required", DialogText(message + "\n\nDraft UUID: " + pending.Key.ToString("D")), "Check again", "Close POS", false, 500);
            if (dialog.ShowDialog() != true) return false;
        }
    }

    private void ConfirmPosting(PostingReply reply)
    {
        // Keep the marker until the operator sees the official number. On restart,
        // lookup shows the same confirmation again, never another posting.
        ShowMetroMessage("Test receipt posted", $"Receipt {reply.ReceiptNumber:000000} was committed.\n\nNo real payment was processed. Use the preview or receipt history to print.");
        ResetDraftIdentity();
        ClearForm();
        _lastConfirmedReceiptNumber = reply.ReceiptNumber;
        StatusText.Text = $"Test receipt {reply.ReceiptNumber:000000} posted · test only";
        // Delete only after the UI has been reset successfully. If deletion fails,
        // the same committed receipt will be confirmed on the next launch.
        RemovePending();
        if (_postingBusy) _receiptPreviewAfterPost = reply.ReceiptNumber;
    }
}
