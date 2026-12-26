using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

internal sealed record CorrectionInstrument(int LineNo, string Method, decimal Amount, string Reference, bool Grouped, bool Reversed)
{
    public string Label => $"{LineNo} · {Method} · {Amount:C2}" + (string.IsNullOrEmpty(Reference) ? "" : " · " + Reference) + (Grouped ? " · grouped" : "") + (Reversed ? " · reversed" : "");
}
internal sealed record CorrectionAllocation(int LineNo, string Matter, string Attorney, string Destination, decimal Amount, decimal Remaining);
internal sealed record CorrectionEvent(long CorrectionId, Guid RequestKey, string Kind, DateOnly EffectiveDate, string Reason, string BankReference, DateTimeOffset RecordedAt, string WorkstationUser, decimal Amount, int[] InstrumentLines, Dictionary<int, decimal> AllocationBreakdown, string? CorrectedBy = null)
{
    public string Label => $"#{CorrectionId} · {EffectiveDate:MM/dd/yyyy} · {Kind.ToUpperInvariant()} · {Amount:C2} · {Reason}" + (string.IsNullOrWhiteSpace(BankReference) ? "" : " · Ref: " + BankReference) + " · Corrected by: " + (CorrectedBy ?? "—");
}
internal sealed record CorrectionDetail(long ReceiptId, long ReceiptNumber, DateOnly ReceiptDate, string ClientName, decimal Total, decimal ReversedAmount, decimal RemainingAmount, string Status, bool BankReviewRequired, bool TestOnly, CorrectionInstrument[] Instruments, CorrectionAllocation[] Allocations, CorrectionEvent[] Events)
{
    public string Summary => $"Original {Total:C2} | Reversed {ReversedAmount:C2} | Remaining receipt-stage credit {RemainingAmount:C2} | {Status.Replace('_', ' ').ToUpperInvariant()}" + (BankReviewRequired ? " | BANK REVIEW REQUIRED" : "");
}
internal sealed record CorrectionDepositReturn(long ReceiptNumber, int LineNo, decimal Amount, long CorrectionId, DateOnly EffectiveDate, string Reason);
internal sealed record CorrectionDepositReview(long GroupId, Guid RequestKey, bool TestOnly, CorrectionDepositReturn[] Returns)
{
    public string Warning => Returns.Length == 0 ? "" : $"HISTORICAL DEPOSIT — {Returns.Length} reversed instrument(s), {Returns.Sum(x => x.Amount):C2}. Bank review required. Original grouping is unchanged.\n" + string.Join("; ", Returns.Select(x => $"Receipt {x.ReceiptNumber:000000}/{x.LineNo}: {x.Amount:C2} (correction #{x.CorrectionId})"));
}
internal sealed record CorrectionRequest(Guid RequestKey, long ReceiptId, long ReceiptNumber, string Kind, int? Instrument, DateOnly EffectiveDate, string Reason, string? BankReference, string WorkstationUser, Dictionary<int, decimal>? Allocations);
internal sealed record CorrectionReply(long CorrectionId, Guid RequestKey, long ReceiptId, long ReceiptNumber, bool TestOnly, bool Replayed);
internal sealed record CorrectionHealth(bool TestOnly, bool Enabled);
internal sealed record StaffPendingCorrection(long StaffId, CorrectionRequest Request);

internal static class FinancialCorrections
{
    private static readonly HttpClient Http = new(TickXLogin.CreateProtectedHandler()) { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(45) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string RecoveryRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell", "TestCorrections");
    private static long WorkspaceStaffId => long.Parse(TickXLogin.DraftScope.Substring("staff:".Length), CultureInfo.InvariantCulture);
    private static string RecoveryDirectory => Path.Combine(RecoveryRoot, $"staff-{WorkspaceStaffId}");
    private static bool CanSubmit => TickXLogin.Current is { } session && session.StaffId == WorkspaceStaffId && session.Permissions.Contains("receipt.void", StringComparer.Ordinal) && session.Permissions.Contains("instrument.return", StringComparer.Ordinal);
    private static string PendingPath => Path.Combine(RecoveryDirectory, "pending.json");
    private static string OwnerLabel => Environment.MachineName + "|" + Environment.UserDomainName + "|" + Environment.UserName;
    internal static async Task<CorrectionDetail> LoadReceipt(long number)
    {
        var s = await Http.GetFromJsonAsync<CorrectionDetail>($"/pos/corrections/receipt/{number}");
        if (s is null || !s.TestOnly || s.ReceiptNumber != number || s.ReceiptId <= 0 || s.Total <= 0 || s.ReversedAmount < 0 || s.RemainingAmount < 0 || s.ReversedAmount + s.RemainingAmount != s.Total || s.Status is not ("posted" or "voided" or "returned" or "partially_returned") || s.Instruments is null || s.Allocations is null || s.Events is null || s.Instruments.Length == 0 || s.Allocations.Length == 0 || s.Instruments.Sum(x => x.Amount) != s.Total || s.Allocations.Sum(x => x.Amount) != s.Total || s.Instruments.Where(x => x.Reversed).Sum(x => x.Amount) != s.ReversedAmount || s.Allocations.Sum(x => x.Remaining) != s.RemainingAmount || s.Allocations.Any(x => x.Remaining < 0 || x.Remaining > x.Amount) || s.Events.Sum(x => x.Amount) != s.ReversedAmount)
            throw new InvalidDataException("Correction status identity or totals mismatch.");
        return s;
    }
    internal static async Task<CorrectionDepositReview> LoadDeposit(DepositDocument doc)
    {
        var s = await Http.GetFromJsonAsync<CorrectionDepositReview>($"/pos/corrections/deposit/{doc.GroupId}");
        if (s is null || !s.TestOnly || s.GroupId != doc.GroupId || s.RequestKey != doc.RequestKey || s.Returns is null || s.Returns.Any(x => !doc.Items.Any(i => i.ReceiptNumber == x.ReceiptNumber && i.LineNo == x.LineNo && i.Amount == x.Amount))) throw new InvalidDataException("Deposit correction identity mismatch.");
        return s;
    }
    internal static void BlockViewerPrinting(Window w)
    {
        CommandManager.AddPreviewCanExecuteHandler(w, (_, e) => { if (e.Command == ApplicationCommands.Print) { e.CanExecute = false; e.Handled = true; } });
        CommandManager.AddPreviewExecutedHandler(w, (_, e) => { if (e.Command == ApplicationCommands.Print) e.Handled = true; });
    }
    private static void Persist(CorrectionRequest request)
    {
        string temp = PendingPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { JsonSerializer.Serialize(file, new StaffPendingCorrection(WorkspaceStaffId, request), Json); file.Flush(true); }
            File.Move(temp, PendingPath, false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static CorrectionRequest? ReadPending()
    {
        if (!File.Exists(PendingPath)) return null;
        var saved = JsonSerializer.Deserialize<StaffPendingCorrection>(File.ReadAllText(PendingPath), Json);
        if (saved is null || saved.StaffId != WorkspaceStaffId) throw new InvalidDataException("Recovery staff identity mismatch. Administrator review required; do not delete it.");
        var p = saved.Request;
        if (p is null || p.RequestKey == Guid.Empty || p.ReceiptNumber <= 0 || p.ReceiptId <= 0 || p.Kind is not ("void" or "return") || p.WorkstationUser != OwnerLabel) throw new InvalidDataException("Pending correction record requires administrator review; do not delete it.");
        return p;
    }
    private static DateOnly CentralToday() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time")));
    private static async Task<CorrectionHealth> Health()
    {
        var h = await Http.GetFromJsonAsync<CorrectionHealth>("/pos/corrections/health");
        if (h is null || !h.TestOnly) throw new InvalidDataException("Test correction service not confirmed."); return h;
    }
    internal static void Show(Window owner, long selectedNumber)
    {
        if (WorkspaceStaffId <= 0 || TickXLogin.Current?.StaffId != WorkspaceStaffId) throw new InvalidOperationException("Authenticate before opening corrections.");
        Directory.CreateDirectory(RecoveryRoot);
        // Preserve the existing cross-process lease, including during legacy cutover.
        using var session = new FileStream(Path.Combine(RecoveryRoot, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (File.Exists(Path.Combine(RecoveryRoot, "pending.json"))) throw new InvalidOperationException("An older workstation-owned correction is unresolved. Administrator must review its exact request key before archiving it. Do not retry it under another staff account.");
        Directory.CreateDirectory(RecoveryDirectory);
        CorrectionRequest? pending = ReadPending();
        long number = pending?.ReceiptNumber ?? selectedNumber;
        var win = new Window { Owner = owner, Title = $"Receipt {number:000000} · Financial Corrections · TEST ONLY", Width = 940, Height = 780, MaxHeight = SystemParameters.WorkArea.Height, MaxWidth = SystemParameters.WorkArea.Width, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(22, 35, 53)), Foreground = Brushes.White };
        var root = new DockPanel { Margin = new Thickness(14) }; var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; footer.Children.Add(status);
        var buttons = new WrapPanel(); footer.Children.Add(buttons);
        Button Btn(string label) { var b = new Button { Content = label, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 4) }; buttons.Children.Add(b); return b; }
        var refresh = Btn("Refresh"); var submit = Btn("Review and record…"); var retry = Btn("Retry exact pending request"); var discard = Btn("Clear rejected request…"); var close = Btn("Close");
        var content = new StackPanel(); root.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); win.Content = root;
        TextBlock Text(string value, bool bold = false) => new() { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        var summary = Text("Loading receipt…", true); content.Children.Add(summary);
        content.Children.Add(Text("Receipt-stage accounting only. Bank returns may create a trust shortage; independent bank and client ledger review required. No bank debit, return fee or refund is posted here."));
        var instrumentsText = Text("", true); content.Children.Add(instrumentsText);
        var eventText = Text("", true); content.Children.Add(eventText);
        var editor = new StackPanel(); content.Children.Add(editor);
        editor.Children.Add(Text("Correction type", true));
        var kind = new ComboBox { ItemsSource = new[] { "Return one instrument (NSF / chargeback / other)", "Void entire ungrouped receipt" }, SelectedIndex = 0 }; editor.Children.Add(kind);
        editor.Children.Add(Text("Returned instrument")); var instrument = new ComboBox { DisplayMemberPath = "Label" }; editor.Children.Add(instrument);
        editor.Children.Add(Text("Effective date (bank return date for a return)")); var date = new DatePicker { SelectedDate = CentralToday().ToDateTime(TimeOnly.MinValue) }; editor.Children.Add(date);
        editor.Children.Add(Text("Reason (e.g. NSF, stop payment, closed account, posting error)")); var reason = new TextBox { MaxLength = 1000, TextWrapping = TextWrapping.Wrap, MinHeight = 45, AcceptsReturn = true }; editor.Children.Add(reason);
        editor.Children.Add(Text("Bank / processor return reference (required for returns; no account or card numbers)")); var bank = new TextBox { MaxLength = 200 }; editor.Children.Add(bank);
        editor.Children.Add(Text("Allocation breakdown", true)); var allocPanel = new StackPanel(); editor.Children.Add(allocPanel);
        var allocationInputs = new Dictionary<int, TextBox>();
        CorrectionDetail? detail = null; bool busy = false, enabled = false, rejected = false;
        void Enable()
        {
            refresh.IsEnabled = close.IsEnabled = !busy;
            editor.IsEnabled = !busy && enabled && CanSubmit && detail != null && pending == null && detail.RemainingAmount > 0;
            submit.IsEnabled = editor.IsEnabled;
            retry.IsEnabled = !busy && enabled && CanSubmit && pending != null && detail != null;
            discard.IsEnabled = !busy && CanSubmit && pending != null && rejected;
        }
        void Allocations()
        {
            allocPanel.Children.Clear(); allocationInputs.Clear();
            instrument.IsEnabled = kind.SelectedIndex == 0;
            if (detail == null) return;
            if (kind.SelectedIndex == 1) { allocPanel.Children.Add(Text("Full void reverses all original allocations. Only an ungrouped, uncorrected receipt is eligible.")); return; }
            if (detail.Allocations.Length == 1) { allocPanel.Children.Add(Text("Single allocation — automatically assigned by database.")); return; }
            allocPanel.Children.Add(Text("Enter exact dollars to reverse for each affected matter. Zero or blank leaves a matter unchanged."));
            foreach (var a in detail.Allocations)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var box = new TextBox { Width = 100, MaxLength = 18, IsEnabled = a.Remaining > 0 }; DockPanel.SetDock(box, Dock.Right); row.Children.Add(box);
                row.Children.Add(Text($"{a.LineNo} · {a.Matter} · {a.Attorney} · {a.Destination} · remaining {a.Remaining:C2}")); allocPanel.Children.Add(row); allocationInputs.Add(a.LineNo, box);
            }
        }
        async Task Load()
        {
            detail = null; enabled = false; var h = await Health(); var d = await LoadReceipt(number);
            if (pending != null && pending.ReceiptId != d.ReceiptId) throw new InvalidDataException("Pending receipt identity mismatch.");
            detail = d; enabled = h.Enabled;
            summary.Text = $"Receipt {d.ReceiptNumber:000000} · {d.ClientName} · {d.ReceiptDate:MM/dd/yyyy}\n" + d.Summary;
            instrumentsText.Text = "Original instruments:\n" + string.Join("\n", d.Instruments.Select(x => x.Label));
            eventText.Text = d.Events.Length == 0 ? "Correction history: none" : "Correction history:\n" + string.Join("\n", d.Events.Select(x => x.Label + " | lines " + string.Join(", ", x.InstrumentLines) + " | allocations " + string.Join(", ", x.AllocationBreakdown.Select(a => $"{a.Key}: {a.Value:C2}"))));
            instrument.ItemsSource = d.Instruments.Where(x => !x.Reversed && x.Method != "Cash").ToArray(); instrument.SelectedIndex = 0; Allocations();
            status.Text = pending != null ? $"Pending request {pending.RequestKey} · receipt {pending.ReceiptNumber:000000} · {pending.Kind} · line {pending.Instrument} · {pending.EffectiveDate:MM/dd/yyyy} · {pending.Reason}. Retry only this exact request under its original staff account." : !CanSubmit ? "Read-only: your account does not have correction submission permission." : h.Enabled ? "TEST ONLY — review carefully before recording an irreversible correction." : "Read-only: correction submission disabled by server.";
        }
        async Task Run(Func<Task> work)
        {
            if (busy) return; busy = true; Enable();
            try { await work(); }
            catch (Exception ex) { status.Text = "Operation not confirmed. " + ex.Message + (pending != null ? " Exact request retained; do not create another correction." : ""); }
            finally { busy = false; Enable(); }
        }
        async Task Send(bool firstAttempt)
        {
            var p = pending ?? throw new InvalidOperationException("No pending request."); rejected = false;
            if (!CanSubmit) throw new InvalidOperationException("Correction submission not authorized; retain any unresolved request for its original operator.");
            using var response = await Http.PostAsJsonAsync("/pos/corrections", p, Json);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                // Middleware or transaction authorization denied this attempt. Only a
                // fresh first attempt can be cleared: a retry may have committed earlier.
                if (firstAttempt) { File.Delete(PendingPath); pending = null; status.Text = $"Correction not submitted (HTTP {(int)response.StatusCode}). No pending request retained."; }
                else status.Text = $"Retry denied (HTTP {(int)response.StatusCode}). Earlier outcome remains unresolved; exact request retained.";
                return;
            }
            if (response.StatusCode == HttpStatusCode.UnprocessableEntity || response.StatusCode == HttpStatusCode.BadRequest)
            {
                rejected = true; status.Text = "Database/API rejected this exact request. Review receipt history and use Clear rejected request only if the intended correction was not recorded."; return;
            }
            response.EnsureSuccessStatusCode();
            var reply = await response.Content.ReadFromJsonAsync<CorrectionReply>(Json);
            if (reply is null || !reply.TestOnly || reply.CorrectionId <= 0 || reply.RequestKey != p.RequestKey || reply.ReceiptId != p.ReceiptId || reply.ReceiptNumber != p.ReceiptNumber) throw new InvalidDataException("Correction response identity mismatch.");
            // Verify persisted event through a separate read before clearing the local recovery file.
            var current = await LoadReceipt(number);
            if (!current.Events.Any(e => e.CorrectionId == reply.CorrectionId && e.RequestKey == p.RequestKey)) throw new InvalidDataException("Committed correction not found in history.");
            File.Delete(PendingPath); pending = null; await Load(); status.Text = $"Correction #{reply.CorrectionId} confirmed" + (reply.Replayed ? " (original request recovered)." : ".") + " Original receipt and numbering retained.";
        }
        kind.SelectionChanged += (_, _) => Allocations(); instrument.SelectionChanged += (_, _) => Allocations();
        refresh.Click += async (_, _) => await Run(Load);
        submit.Click += async (_, _) => await Run(async () => {
            var d = detail ?? throw new InvalidOperationException("Load receipt first.");
            if (!enabled || !CanSubmit || pending != null) throw new InvalidOperationException("Correction submission unavailable.");
            bool isVoid = kind.SelectedIndex == 1; var i = instrument.SelectedItem as CorrectionInstrument;
            if (isVoid && (d.Status != "posted" || d.Instruments.Any(x => x.Grouped))) throw new InvalidOperationException("Full void requires an ungrouped receipt with no previous reversal.");
            if (!isVoid && (i == null || i.Reversed || i.Method == "Cash")) throw new InvalidOperationException("Select an eligible noncash instrument.");
            if (date.SelectedDate is not DateTime dt) throw new InvalidOperationException("Enter effective date.");
            var effective = DateOnly.FromDateTime(dt); if (effective < d.ReceiptDate || effective > CentralToday()) throw new InvalidOperationException("Effective date must be between receipt date and today.");
            if (string.IsNullOrWhiteSpace(reason.Text) || (!isVoid && string.IsNullOrWhiteSpace(bank.Text))) throw new InvalidOperationException("Reason and (for return) bank reference are required.");
            decimal amount = isVoid ? d.Total : i!.Amount; Dictionary<int, decimal>? map = null;
            if (!isVoid && d.Allocations.Length > 1)
            {
                map = new(); foreach (var a in d.Allocations)
                {
                    string raw = allocationInputs[a.LineNo].Text.Trim(); if (raw == "") continue;
                    if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || v < 0 || v > a.Remaining || v != decimal.Round(v, 2)) throw new InvalidOperationException("Invalid allocation amount (use dollars and cents)."); if (v > 0) map.Add(a.LineNo, v);
                }
                if (map.Values.Sum() != amount) throw new InvalidOperationException("Allocation amounts must equal the returned instrument.");
            }
            if (MessageBox.Show(win, $"Record {(isVoid ? "full receipt void" : "instrument return")} of {amount:C2} for receipt {number:000000}?\nEffective: {effective:MM/dd/yyyy}\nReason: {reason.Text.Trim()}\nThis is permanent in neolaw_test. Original receipt remains; no bank settlement or fee is posted." + (!isVoid && i!.Grouped ? "\nWARNING: instrument belongs to a prepared deposit; bank review required." : ""), "Confirm TEST correction", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            var request = new CorrectionRequest(Guid.NewGuid(), d.ReceiptId, d.ReceiptNumber, isVoid ? "void" : "return", isVoid ? null : i!.LineNo, effective, reason.Text.Trim(), bank.Text.Trim(), OwnerLabel, map);
            if (!CanSubmit) throw new InvalidOperationException("Correction permission no longer available.");
            Persist(request); pending = request; await Send(true);
        });
        retry.Click += async (_, _) => await Run(() => Send(false));
        discard.Click += async (_, _) => await Run(async () => {
            if (pending == null || !rejected || !CanSubmit) return; var current = await LoadReceipt(number);
            if (current.Events.Any(e => e.RequestKey == pending.RequestKey)) throw new InvalidOperationException("This request key exists in history. Administrator review required; do not clear it.");
            if (MessageBox.Show(win, "Only clear after confirming that the intended correction was not recorded. An exact retry was explicitly rejected. Clearing removes the local request, not any database record. Continue?", "Clear rejected local request", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            File.Delete(PendingPath); pending = null; rejected = false; await Load();
        });
        close.Click += (_, _) => win.Close(); win.Closing += (_, e) => { if (busy) e.Cancel = true; }; win.Loaded += async (_, _) => await Run(Load);
        Enable(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(win); win.ShowDialog();
    }
}
