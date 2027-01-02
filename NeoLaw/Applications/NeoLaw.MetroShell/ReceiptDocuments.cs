using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Printing;
using System.Xml.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

// Document data comes exclusively from committed receipt rows, not the editor or Clio.
internal sealed record ReceiptHistoryRow(long ReceiptNumber, DateOnly ReceiptDate, string ClientName, decimal Total, string Destination, decimal ReversedAmount, decimal RemainingAmount, string Status, string? PostedBy = null)
{
    public string PostedByLabel => PostedBy ?? "—";
}
internal sealed record ReceiptDocumentAllocation(string Matter, string Attorney, string Destination, string Purpose, decimal Amount, int LineNo = 0);
internal sealed record ReceiptDocumentInstrument(string Method, decimal Amount, string Payer, bool ThirdParty, string Reference, int LineNo = 0);
internal sealed record PostedReceiptDocument(long ReceiptNumber, DateOnly ReceiptDate, string ClientName, decimal Total,
    ReceiptDocumentAllocation[] Allocations, ReceiptDocumentInstrument[] Instruments, bool TestOnly,
    string? PostedBy = null, DateTimeOffset PostedAt = default, DateTimeOffset SnapshotAt = default, ReceiptDocumentCorrection? Correction = null)
{
    public bool Corrected => Correction is { ReversedAmount: > 0 };
    public string Title => Correction?.Status switch { "voided" => "VOIDED RECEIPT CONFIRMATION", "returned" => "RETURNED PAYMENT CONFIRMATION", "partially_returned" => "AMENDED RECEIPT", _ => "PAYMENT RECEIPT" };
    public string Actor => string.IsNullOrWhiteSpace(PostedBy) ? "—" : PostedBy;
    public string AsOf => SnapshotAt.ToLocalTime().ToString("MM/dd/yyyy h:mm tt zzz", CultureInfo.InvariantCulture);
}
internal sealed record ReceiptDocumentCorrection(long ReceiptId, long ReceiptNumber, DateOnly ReceiptDate, string ClientName, decimal Total, decimal ReversedAmount, decimal RemainingAmount, string Status, bool BankReviewRequired, bool TestOnly,
    ReceiptCorrectionInstrument[] Instruments, ReceiptCorrectionAllocation[] Allocations, ReceiptCorrectionEvent[] Events);
internal sealed record ReceiptCorrectionInstrument(int LineNo, string Method, decimal Amount, bool Reversed);
internal sealed record ReceiptCorrectionAllocation(int LineNo, decimal Amount, decimal Remaining);
internal sealed record ReceiptCorrectionEvent(long CorrectionId, string Kind, DateOnly EffectiveDate, string Reason, DateTimeOffset RecordedAt, decimal Amount, int[] InstrumentLines, Dictionary<int, decimal> AllocationBreakdown, string? CorrectedBy = null);
internal sealed record ReceiptBranding(string FirmName, string Address, string Telephone, string? LogoPath = null);

// Shared cell behavior: evaluate the rendered text at tooltip-opening time,
// after WPF has applied the current column width, font and DPI.
internal static class GridOverflowToolTip
{
    internal static void Apply(Style style)
    {
        style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.NoWrap));
        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,
            new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self }));
        style.Setters.Add(new EventSetter(FrameworkElement.ToolTipOpeningEvent,
            new ToolTipEventHandler(OnOpening)));
    }

    private static void OnOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is not TextBlock text || string.IsNullOrWhiteSpace(text.Text) || !text.IsArrangeValid)
        { e.Handled = true; return; }
        double available = text.ActualWidth - text.Padding.Left - text.Padding.Right;
        if (!double.IsFinite(available) || available <= 0)
        { e.Handled = true; return; }
        var measured = new FormattedText(text.Text, CultureInfo.CurrentCulture,
            text.FlowDirection, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
            text.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(text).PixelsPerDip);
        // Small tolerance prevents a tooltip from opening for subpixel rounding alone.
        if (measured.WidthIncludingTrailingWhitespace <= available + 0.5) e.Handled = true;
    }
}

internal static class ReceiptDocumentRenderer
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    internal static string Money(decimal amount) => amount.ToString("C2", Us);
    internal static ReceiptBranding ReadBranding()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell", "receipt-branding.json");
        if (!File.Exists(path)) return new("NeoLaw", "", "");
        var branding = JsonSerializer.Deserialize<ReceiptBranding>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (branding is null || string.IsNullOrWhiteSpace(branding.FirmName)) throw new InvalidDataException("Invalid receipt branding.");
        return branding;
    }
    internal static void Validate(PostedReceiptDocument r)
    {
        if (!r.TestOnly || r.ReceiptNumber <= 0 || r.Total <= 0 || r.PostedAt == default || r.SnapshotAt == default ||
            r.Allocations is null || r.Instruments is null || r.Allocations.Length == 0 || r.Instruments.Length == 0 ||
            r.Allocations.Any(x => x.Amount <= 0 || x.LineNo <= 0) || r.Instruments.Any(x => x.Amount <= 0 || x.LineNo <= 0) ||
            r.Allocations.Select(x => x.LineNo).Distinct().Count() != r.Allocations.Length || r.Instruments.Select(x => x.LineNo).Distinct().Count() != r.Instruments.Length ||
            r.Allocations.Sum(x => x.Amount) != r.Total || r.Instruments.Sum(x => x.Amount) != r.Total)
            throw new InvalidDataException("Invalid posted receipt document.");
        var c = r.Correction ?? throw new InvalidDataException("Correction snapshot missing. Install migration 35.");
        if (!c.TestOnly || c.ReceiptId <= 0 || c.ReceiptNumber != r.ReceiptNumber || c.ReceiptDate != r.ReceiptDate || c.ClientName != r.ClientName || c.Total != r.Total ||
            c.ReversedAmount < 0 || c.RemainingAmount < 0 || c.ReversedAmount + c.RemainingAmount != r.Total ||
            c.Instruments is null || c.Allocations is null || c.Events is null || c.Instruments.Length != r.Instruments.Length || c.Allocations.Length != r.Allocations.Length ||
            c.Instruments.Select(x => x.LineNo).Distinct().Count() != c.Instruments.Length || c.Allocations.Select(x => x.LineNo).Distinct().Count() != c.Allocations.Length ||
            r.Instruments.Any(x => !c.Instruments.Any(y => y.LineNo == x.LineNo && y.Amount == x.Amount && y.Method == x.Method)) ||
            r.Allocations.Any(x => !c.Allocations.Any(y => y.LineNo == x.LineNo && y.Amount == x.Amount && y.Remaining >= 0 && y.Remaining <= y.Amount)) ||
            c.Instruments.Where(x => x.Reversed).Sum(x => x.Amount) != c.ReversedAmount || c.Allocations.Sum(x => x.Remaining) != c.RemainingAmount ||
            c.Events.Any(x => x.CorrectionId <= 0 || x.Amount <= 0 || x.Kind is not ("void" or "return") || x.EffectiveDate == default || x.RecordedAt == default || x.InstrumentLines is null || x.AllocationBreakdown is null) ||
            c.Events.Select(x => x.CorrectionId).Distinct().Count() != c.Events.Length || c.Events.Sum(x => x.Amount) != c.ReversedAmount)
            throw new InvalidDataException("Receipt correction identity or totals mismatch.");
        var lines = c.Events.SelectMany(x => x.InstrumentLines).ToArray();
        if (!lines.OrderBy(x => x).SequenceEqual(c.Instruments.Where(x => x.Reversed).Select(x => x.LineNo).OrderBy(x => x)) ||
            c.Events.Any(e => e.InstrumentLines.Length == 0 || e.InstrumentLines.Any(n => !c.Instruments.Any(i => i.LineNo == n)) ||
                c.Instruments.Where(i => e.InstrumentLines.Contains(i.LineNo)).Sum(i => i.Amount) != e.Amount ||
                e.AllocationBreakdown.Any(a => a.Value <= 0 || !c.Allocations.Any(x => x.LineNo == a.Key)) || e.AllocationBreakdown.Values.Sum() != e.Amount) ||
            c.Allocations.Any(a => c.Events.Sum(e => e.AllocationBreakdown.GetValueOrDefault(a.LineNo)) != a.Amount - a.Remaining))
            throw new InvalidDataException("Correction line mapping mismatch.");
        var expected = c.ReversedAmount == 0 ? "posted" : c.Events.Any(e => e.Kind == "void") ? "voided" : c.RemainingAmount == 0 ? "returned" : "partially_returned";
        if (c.Status != expected || (expected == "voided" && (c.Events.Length != 1 || c.RemainingAmount != 0))) throw new InvalidDataException("Correction status mismatch.");
    }
    internal static string TitleFor(PostedReceiptDocument r, bool historical) => historical ? "PAYMENT RECEIPT" : r.Title;
    internal static string InstrumentStatus(PostedReceiptDocument r, int line) => r.Correction!.Events.FirstOrDefault(e => e.InstrumentLines.Contains(line)) is { } e
        ? (e.Kind == "void" ? "Voided" : "Returned") + $" · #{e.CorrectionId}" : "Not reversed";
    internal static decimal Remaining(PostedReceiptDocument r, int line) => r.Correction!.Allocations.Single(x => x.LineNo == line).Remaining;
    internal static string EventLabel(ReceiptCorrectionEvent e) => $"#{e.CorrectionId} · {e.Kind.ToUpperInvariant()} · {e.EffectiveDate:MM/dd/yyyy} · {Money(e.Amount)}\nReason: {e.Reason}\nCorrected by: {e.CorrectedBy ?? "—"}";
    internal static FlowDocument Build(PostedReceiptDocument receipt, ReceiptBranding branding, bool copy, bool historical = false)
    {
        Validate(receipt);
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12,
            Foreground = Brushes.Black,
            Background = Brushes.White,
            PageWidth = 816,
            PageHeight = 1056,
            PagePadding = new Thickness(42),
            ColumnWidth = 732
        };
        void Line(string text, double size = 12, bool bold = false, TextAlignment align = TextAlignment.Left, double indent = 0, double after = 3)
        {
            doc.Blocks.Add(new Paragraph(new Run(text))
            {
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(indent, 2, 0, after),
                TextAlignment = align
            });
        }
        Line("TEST COPY — NOT A VALID PAYMENT RECEIPT", 12, true, TextAlignment.Center);
        Line(branding.FirmName, 24, true, TextAlignment.Center);
        if (!string.IsNullOrWhiteSpace(branding.Address)) Line(branding.Address.Replace("/n", "\n"), 11, false, TextAlignment.Center);
        if (!string.IsNullOrWhiteSpace(branding.Telephone)) Line(branding.Telephone, 11, false, TextAlignment.Center);
        Line(TitleFor(receipt, historical) + (copy ? " · COPY" : ""), 18, true);
        if (historical) Line("SUPERSEDED — HISTORICAL ORIGINAL — NOT PRINTABLE", 12, true);
        Line($"Receipt {receipt.ReceiptNumber:000000}     |     {receipt.ReceiptDate:MM/dd/yyyy}", 14, true);
        Line("Client credited: " + receipt.ClientName, 14, true);
        Line("Posted by: " + receipt.Actor);
        Line(receipt.Corrected && !historical ? "ORIGINAL PAYMENT INSTRUMENTS" : "PAYMENT RECEIVED", 12, true);
        foreach (var i in receipt.Instruments)
        {
            Line($"{i.Method}  —  {Money(i.Amount)}", 13, true, indent: 8, after: 1);
            if (receipt.Corrected && !historical) Line(InstrumentStatus(receipt, i.LineNo), 10, true, indent: 16, after: 1);
            Line("Received from: " + i.Payer + (i.ThirdParty ? " (third-party payer)" : ""), indent: 16, after: 1);
            // Only check-like references appear on customer copies.
            if (!string.IsNullOrWhiteSpace(i.Reference) && i.Method is ("Check" or "Money Order" or "Cashier's Check"))
                Line("Reference: " + i.Reference, indent: 16);
        }
        Line("ALLOCATION OF PAYMENT", 12, true);
        foreach (var a in receipt.Allocations)
        {
            Line($"{a.Destination}  —  {Money(a.Amount)}  |  {a.Attorney}", 13, true, indent: 8, after: 1);
            Line(string.IsNullOrWhiteSpace(a.Matter) ? "Client account — no matter" : a.Matter, indent: 16, after: 1);
            if (!string.IsNullOrWhiteSpace(a.Purpose)) Line(a.Purpose, indent: 16);
            if (receipt.Corrected && !historical) Line("Remaining allocation credit: " + Money(Remaining(receipt, a.LineNo)), 11, true, indent: 16);
        }
        Line((receipt.Corrected ? "ORIGINAL TOTAL   " : "TOTAL RECEIVED   ") + Money(receipt.Total), 20, true, TextAlignment.Right);
        if (receipt.Corrected && !historical)
        {
            Line("Reversed   " + Money(receipt.Correction!.ReversedAmount), 13, true, TextAlignment.Right);
            Line("REMAINING RECEIPT CREDIT   " + Money(receipt.Correction.RemainingAmount), 18, true, TextAlignment.Right);
            foreach (var e in receipt.Correction.Events) Line(EventLabel(e), 11);
            Line("Correction of original receipt; no new payment. Remaining credit is not the current trust balance.", 10);
        }
        Line("Status as of: " + receipt.AsOf, 9);
        // Internal memo intentionally excluded from all customer-facing documents.
        Line("Acknowledgment of receipt only; not confirmation of bank settlement.", 10);
        return doc;
    }
}

public partial class MainWindow
{
    private long? _receiptPreviewAfterPost;
    private static readonly HttpClient ReceiptReadHttp = new(TickXLogin.CreateProtectedHandler()) { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(12) };
    private async Task OpenReceiptPreviewAsync(long number, bool copy, Window? owner = null)
    {
        owner ??= this;
        bool wasEnabled = owner.IsEnabled;
        owner.IsEnabled = false;
        try
        {
            var receipt = await ReceiptReadHttp.GetFromJsonAsync<PostedReceiptDocument>($"/pos/receipt-documents/{number}");
            if (receipt is null || receipt.ReceiptNumber != number || !receipt.TestOnly) throw new InvalidDataException("Receipt identity mismatch.");
            ReceiptDocumentRenderer.Validate(receipt);
            var branding = ReceiptDocumentRenderer.ReadBranding();
            var window = new Window
            {
                Owner = owner,
                Title = $"Test receipt {number:000000}",
                Width = 760,
                Height = 740,
                MaxHeight = SystemParameters.WorkArea.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Brushes.White
            };
            var panel = new DockPanel();
            var toolbar = new WrapPanel { Margin = new Thickness(12) };
            var layoutPicker = new ComboBox { Width = 170, Margin = new Thickness(0, 0, 8, 4), Padding = new Thickness(4) };
            void Option(ReceiptLayout layout, string label) => layoutPicker.Items.Add(new ComboBoxItem { Content = label, Tag = layout });
            Option(ReceiptLayout.HalfLetter, "Letter — half page"); Option(ReceiptLayout.DualLetter, "Letter — dual copy");
            Option(ReceiptLayout.FullLetter, "Letter — full page"); Option(ReceiptLayout.Thermal80, "Thermal — 80 mm"); Option(ReceiptLayout.Thermal58, "Thermal — 58 mm");
            if (IndividualTrustActivity.Eligible(receipt)) Option(ReceiptLayout.TrustActivity, IndividualTrustActivity.Heading(receipt));
            var print = new Button { Content = "Print / PDF…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
            var historical = new CheckBox { Content = "Historical original (view only)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4), Visibility = receipt.Corrected ? Visibility.Visible : Visibility.Collapsed };
            var close = new Button { Content = "Close", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
            var status = new TextBlock { Margin = new Thickness(12, 4, 0, 8), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black };
            toolbar.Children.Add(layoutPicker); toolbar.Children.Add(print); toolbar.Children.Add(historical); toolbar.Children.Add(close);
            var top = new StackPanel(); top.Children.Add(toolbar); top.Children.Add(status);
            DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
            var host = new ContentControl(); panel.Children.Add(host); window.Content = panel;
            FinancialCorrections.BlockViewerPrinting(window);
            bool printBusy = false, layoutValid = false;
            window.Closing += (_, e) => { if (printBusy) e.Cancel = true; };
            ReceiptLayout CurrentLayout() => (ReceiptLayout)((ComboBoxItem)layoutPicker.SelectedItem).Tag;
            bool Historical() => layoutPicker.SelectedItem is ComboBoxItem item &&
                (ReceiptLayout)item.Tag != ReceiptLayout.TrustActivity && receipt.Corrected && historical.IsChecked == true;
            string PreviewStatus(ReceiptLayout layout) => layout == ReceiptLayout.TrustActivity
                ? "Individual activity worksheet · Retain prior handwritten sheets"
                : Historical() ? "Superseded original · View only"
                : (receipt.Correction!.Status switch
                {
                    "voided" => "Voided receipt confirmation",
                    "returned" => "Returned payment confirmation",
                    "partially_returned" => "Amended receipt",
                    _ => "Posted receipt"
                }) + " · Ready to print";
            void Render()
            {
                try
                {
                    var layout = CurrentLayout();
                    // A trust worksheet is always a current internal document, never a historical receipt.
                    historical.Visibility = receipt.Corrected && layout != ReceiptLayout.TrustActivity
                        ? Visibility.Visible : Visibility.Collapsed;
                    var document = ReceiptLayouts.Build(receipt, branding, copy, layout, ReceiptLayouts.PreviewSize(layout), out var note, Historical());
                    host.Content = document is FixedDocument fixedDoc
                        ? (object)new DocumentViewer { Document = fixedDoc, Zoom = 75 }
                        : new FlowDocumentPageViewer { Document = (FlowDocument)document, Zoom = 75 };
                    layoutValid = true;
                    status.Text = PreviewStatus(layout) + (string.IsNullOrWhiteSpace(note) ? "" : "\n" + note);
                    print.IsEnabled = !printBusy && !Historical();
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Receipt layout: " + ex.GetType().Name); host.Content = null; layoutValid = false; print.IsEnabled = false; status.Text = "Layout unavailable; receipt remains posted."; }
            }
            historical.Checked += (_, _) => Render(); historical.Unchecked += (_, _) => Render();
            layoutPicker.SelectionChanged += (_, _) =>
            {
                if (layoutPicker.SelectedItem is null) return;
                if (CurrentLayout() == ReceiptLayout.TrustActivity && historical.IsChecked == true)
                    historical.IsChecked = false;
                else Render();
            };
            layoutPicker.SelectedItem = layoutPicker.Items.OfType<ComboBoxItem>().First(x => (ReceiptLayout)x.Tag == ReceiptLayouts.ReadDefault());
            close.Click += (_, _) => window.Close();
            print.Click += async (_, _) =>
            {
                if (printBusy || Historical() || !layoutValid) return;
                printBusy = true; print.IsEnabled = layoutPicker.IsEnabled = close.IsEnabled = historical.IsEnabled = false;
                try
                {
                    var layout = CurrentLayout();
                    var dialog = new PrintDialog();
                    if (dialog.ShowDialog() != true) { status.Text = "Print cancelled; receipt unchanged."; return; }
                    var fresh = await ReceiptReadHttp.GetFromJsonAsync<PostedReceiptDocument>($"/pos/receipt-documents/{number}");
                    if (fresh is null || fresh.ReceiptNumber != number) throw new InvalidDataException("Receipt identity mismatch.");
                    ReceiptDocumentRenderer.Validate(fresh);
                    // Compare all projected document fields except the read timestamp. A changed receipt requires review and another explicit print click.
                    bool changed = JsonSerializer.Serialize(receipt with { SnapshotAt = default }) != JsonSerializer.Serialize(fresh with { SnapshotAt = default });
                    receipt = fresh;
                    if (changed) { Render(); status.Text = "Receipt status or attribution changed. Review the refreshed document, then print again."; return; }
                    Render();
                    if (!layoutValid) return;
                    var width = dialog.PrintableAreaWidth; var height = dialog.PrintableAreaHeight;
                    if (ReceiptLayouts.IsThermal(layout))
                    {
                        var nominal = ReceiptLayouts.PreviewSize(layout).Width;
                        var queue = dialog.PrintQueue;
                        static string Mm(double? dip) => dip.HasValue ? (dip.Value * 25.4 / 96).ToString("0.0", CultureInfo.InvariantCulture) : "unknown";
                        // OEM media names may not map to the managed PageMediaSize enum.
                        static (double? Width, double? Height) TicketMedia(PrintTicket ticket)
                        {
                            using var xml = ticket.GetXmlStream();
                            var root = XDocument.Load(xml);
                            XNamespace f = "http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework";
                            bool Named(XElement e, string local) => ((string?)e.Attribute("name"))?.Split(':').Last() == local;
                            var option = root.Descendants(f + "Feature").FirstOrDefault(e => Named(e, "PageMediaSize"))?.Element(f + "Option");
                            double? Read(string name)
                            {
                                var value = option?.Elements(f + "ScoredProperty").FirstOrDefault(e => Named(e, name))?.Element(f + "Value")?.Value;
                                return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n > 0 ? n * 96 / 25400 : null;
                            }
                            return (Read("MediaSizeWidth") ?? ticket.PageMediaSize?.Width, Read("MediaSizeHeight") ?? ticket.PageMediaSize?.Height);
                        }
                        bool Matches(double? w) => w.HasValue && double.IsFinite(w.Value) && Math.Abs(w.Value - nominal) <= 12;
                        PrintTicket? chosen = null;
                        PageImageableArea? area = null;
                        double paperWidth = 0, paperHeight = 0, printableWidth = 0;
                        string diagnostic = "No compatible thermal ticket.";
                        bool TryTicket(string source, PrintTicket? candidate)
                        {
                            if (candidate is null) return false;
                            try
                            {
                                var media = TicketMedia(candidate);
                                var caps = queue.GetPrintCapabilities(candidate);
                                var capWidth = caps.OrientedPageMediaWidth;
                                var capHeight = caps.OrientedPageMediaHeight;
                                var imageable = caps.PageImageableArea;
                                diagnostic = $"Printer: {queue.FullName}; source {source}; ticket {Mm(media.Width)} x {Mm(media.Height)} mm; capabilities {Mm(capWidth)} x {Mm(capHeight)} mm; imageable {Mm(imageable?.ExtentWidth)} x {Mm(imageable?.ExtentHeight)} mm";
                                System.Diagnostics.Debug.WriteLine("NeoLaw thermal: " + diagnostic);
                                if (!Matches(media.Width ?? capWidth) || (capWidth.HasValue && !Matches(capWidth)) || candidate.PageOrientation == PageOrientation.Landscape || candidate.PageOrientation == PageOrientation.ReverseLandscape) return false;
                                var w = media.Width ?? capWidth ?? 0;
                                var h = media.Height ?? capHeight ?? 0;
                                if (!double.IsFinite(h) || h < 150 || imageable is null || !double.IsFinite(imageable.ExtentWidth) || imageable.ExtentWidth < nominal - 65 || imageable.ExtentWidth > w + 2 || !double.IsFinite(imageable.ExtentHeight) || imageable.ExtentHeight <= 0 || imageable.ExtentHeight > h + 2) return false;
                                chosen = candidate; area = imageable; paperWidth = w; paperHeight = h; printableWidth = imageable.ExtentWidth;
                                return true;
                            }
                            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"NeoLaw thermal {source}: {ex.GetType().Name}: {ex.Message}"); return false; }
                        }
                        // Keep a valid dialog selection; otherwise retrieve the selected queue's own
                        // complete ticket, preserving its vendor-specific media and DEVMODE data.
                        if (!TryTicket("dialog", dialog.PrintTicket))
                        {
                            queue.Refresh();
                            if (!TryTicket("queue user defaults", queue.UserPrintTicket) && !TryTicket("queue printer defaults", queue.DefaultPrintTicket))
                                throw new InvalidOperationException("No compatible thermal print ticket. " + diagnostic);
                            System.Diagnostics.Debug.WriteLine("NeoLaw thermal: using selected queue defaults instead of incompatible dialog ticket.");
                        }
                        dialog.PrintTicket = chosen!;
                        width = paperWidth;
                        height = paperHeight;
                        var thermalDoc = (FlowDocument)ReceiptLayouts.Build(receipt, branding, copy, layout, new Size(width, height), out var thermalNote);
                        // Use physical page dimensions and respect the driver's non-printable margins.
                        var left = Math.Max(8, area?.OriginWidth ?? (width - printableWidth) / 2);
                        var top = Math.Max(8, area?.OriginHeight ?? 0);
                        var right = Math.Max(8, area is null ? (width - printableWidth) / 2 : width - area.OriginWidth - area.ExtentWidth);
                        var bottom = Math.Max(8, area is null ? 0 : height - area.OriginHeight - area.ExtentHeight);
                        if (width - left - right < 120 || height - top - bottom < 100) throw new InvalidOperationException("Invalid thermal imageable area. " + diagnostic);
                        thermalDoc.PagePadding = new Thickness(left, top, right, bottom);
                        thermalDoc.ColumnWidth = width - left - right;
                        var thermalPaginator = ((IDocumentPaginatorSource)thermalDoc).DocumentPaginator;
                        thermalPaginator.PageSize = new Size(width, height);
                        dialog.PrintDocument(thermalPaginator, $"NeoLaw TEST {layout} {number:000000}");
                        status.Text = "Print job submitted (not delivery confirmation). " + thermalNote;
                        return;
                    }
                    else if (layout == ReceiptLayout.TrustActivity)
                    {
                        var ticket = dialog.PrintTicket; var caps = dialog.PrintQueue.GetPrintCapabilities(ticket);
                        double w = ticket.PageMediaSize?.Width ?? caps.OrientedPageMediaWidth ?? 0, h = ticket.PageMediaSize?.Height ?? caps.OrientedPageMediaHeight ?? 0;
                        var area = caps.PageImageableArea;
                        if (Math.Abs(w - 816) > 5 || Math.Abs(h - 1056) > 5 || area == null || area.OriginWidth > 48 || area.OriginHeight > 48 || area.OriginWidth + area.ExtentWidth < 768 || area.OriginHeight + area.ExtentHeight < 1008 || ticket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape or PageOrientation.ReversePortrait) throw new InvalidOperationException("Select portrait US Letter.");
                        width = 816; height = 1056;
                    }
                    else if (width < 650 || width > 850 || height < 850 || height > 1100) throw new InvalidOperationException("Select portrait letter paper in printer properties.");
                    var document = ReceiptLayouts.Build(receipt, branding, copy, layout, new Size(width, height), out var note);
                    var paginator = document.DocumentPaginator;
                    paginator.PageSize = new Size(width, height);
                    dialog.PrintDocument(paginator, $"NeoLaw TEST {layout} {number:000000}");
                    status.Text = "Print job submitted (not delivery confirmation). " + note;
                }
                catch (InvalidOperationException ex) { status.Text = ex.Message + " Original receipt retained."; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Receipt print: " + ex.GetType().Name); status.Text = "Print not confirmed; original receipt retained. Recheck correction status before retrying."; }
                finally { printBusy = false; layoutPicker.IsEnabled = close.IsEnabled = historical.IsEnabled = true; print.IsEnabled = layoutValid && !Historical(); }
            };
            NeoLaw.SharedUI.NeoLawWindowTheme.Attach(window);
            owner.IsEnabled = wasEnabled;
            if (owner.IsVisible) window.ShowDialog();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Receipt document: " + ex.GetType().Name);
            owner.IsEnabled = wasEnabled;
            if (owner.IsVisible) MessageBox.Show(owner, $"Receipt {number:000000} is retained. Use receipt history to try again. Do not repost the payment.", "Receipt document unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { owner.IsEnabled = wasEnabled; }
    }
    private async void ReceiptHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_postingBusy || _pendingPosting is not null || _draftTransition) return;
        if (!RequireConnector("Receipt Browse")) return;
        var window = new Window
        {
            Owner = this,
            Title = "Posted receipts · TEST ONLY",
            Width = 1100,
            Height = 590,
            MaxWidth = SystemParameters.WorkArea.Width,
            MaxHeight = SystemParameters.WorkArea.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = MakeBrush("#162335"),
            Foreground = Brushes.White
        };
        var panel = new DockPanel { Margin = new Thickness(14) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        header.Children.Add(new TextBlock { Text = "Find a posted receipt", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        var actions = new WrapPanel();
        var query = new TextBox { Width = 265, MaxLength = 200, Padding = new Thickness(5), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Receipt number, client, matter, payer, attorney initials, method, account or YYYY-MM-DD" };
        Button ButtonFor(string label) => new() { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 0) };
        var search = ButtonFor("Search"); var older = ButtonFor("Older 100"); var preview = ButtonFor("Preview / reprint"); var corrections = ButtonFor("Financial corrections…");
        var commands = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        commands.Children.Add(preview); commands.Children.Add(corrections); header.Children.Add(commands);
        actions.Children.Add(query); actions.Children.Add(search); actions.Children.Add(older); header.Children.Add(actions);
        var status = new TextBlock { Margin = new Thickness(0, 6, 0, 0) }; header.Children.Add(status);
        DockPanel.SetDock(header, Dock.Top); panel.Children.Add(header);
        var list = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            Background = Brushes.White,
            Foreground = Brushes.Black
        };
        void Column(string title, string field, double width, string? format = null, bool flexible = false)
        {
            var binding = new Binding(field); if (format is not null) binding.StringFormat = format;
            var style = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);
            GridOverflowToolTip.Apply(style);
            if (format == "C2") style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            list.Columns.Add(new DataGridTextColumn { Header = title, Binding = binding, Width = new DataGridLength(width, flexible ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Pixel), MinWidth = flexible ? 65 : width, ElementStyle = style });
        }
        Column("Receipt", "ReceiptNumber", 76, "000000"); Column("Date", "ReceiptDate", 89, "MM/dd/yyyy"); Column("Client", "ClientName", 1.5, flexible: true); Column("Posted by", "PostedByLabel", 1, flexible: true); Column("Account", "Destination", 77); Column("Original", "Total", 100, "C2"); Column("Reversed", "ReversedAmount", 100, "C2"); Column("Remaining", "RemainingAmount", 100, "C2"); Column("Status", "Status", 1, flexible: true);
        panel.Children.Add(list); window.Content = panel;
        ReceiptHistoryRow[] rows = Array.Empty<ReceiptHistoryRow>(); string activeQuery = ""; bool busy = false;
        void UpdateCommands()
        {
            bool selected = !busy && list.SelectedItem is ReceiptHistoryRow;
            search.IsEnabled = query.IsEnabled = !busy;
            older.IsEnabled = !busy && rows.Length == 100;
            preview.IsEnabled = selected;
            corrections.IsEnabled = selected && TickXLogin.Current is { } actor && actor.Permissions.Contains("receipt.void") && actor.Permissions.Contains("instrument.return");
        }
        list.SelectionChanged += (_, _) => UpdateCommands();
        UpdateCommands();
        async Task Load(bool next)
        {
            if (busy) return; busy = true; UpdateCommands(); status.Text = "Loading receipts…";
            try
            {
                string requested = next ? activeQuery : query.Text.Trim();
                string uri = "/pos/receipt-documents?q=" + Uri.EscapeDataString(requested) + (next && rows.Length > 0 ? "&before=" + rows.Min(r => r.ReceiptNumber).ToString(CultureInfo.InvariantCulture) : "");
                var result = await ReceiptReadHttp.GetFromJsonAsync<ReceiptHistoryRow[]>(uri) ?? throw new InvalidDataException();
                if (!window.IsVisible) return;
                if (result.Any(r => r.Status is not ("posted" or "voided" or "returned" or "partially_returned") || r.ReversedAmount + r.RemainingAmount != r.Total)) throw new InvalidDataException("Receipt correction status unavailable.");
                if (next && result.Length == 0) { status.Text = "No older matching receipts."; return; }
                activeQuery = requested; rows = result; list.ItemsSource = rows; status.Text = $"{rows.Length} posted receipt(s) on this page · test database";
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Receipt history: " + ex.GetType().Name); status.Text = "History unavailable. No financial records changed."; }
            finally { busy = false; UpdateCommands(); }
        }
        search.Click += async (_, _) => await Load(false); older.Click += async (_, _) => await Load(true);
        async Task PreviewSelected()
        {
            if (busy || list.SelectedItem is not ReceiptHistoryRow row) return;
            busy = true; UpdateCommands(); try { await OpenReceiptPreviewAsync(row.ReceiptNumber, true, window); } finally { busy = false; UpdateCommands(); }
        }
        preview.Click += async (_, _) => await PreviewSelected();
        query.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await Load(false); } };
        list.MouseDoubleClick += async (_, e) =>
        {
            if (e.OriginalSource is not DependencyObject source) return;
            // Avoid opening on a column header, scrollbar or blank area.
            if (ItemsControl.ContainerFromElement(list, source) is DataGridRow) await PreviewSelected();
        };
        corrections.Click += async (_, _) => { if (!corrections.IsEnabled || busy || list.SelectedItem is not ReceiptHistoryRow row) return; busy = true; UpdateCommands(); try { FinancialCorrections.Show(window, row.ReceiptNumber); } catch (Exception ex) { MessageBox.Show(window, "Correction center unavailable: " + ex.Message, "Financial corrections", MessageBoxButton.OK, MessageBoxImage.Warning); } finally { busy = false; UpdateCommands(); } await Load(false); };
        window.Loaded += async (_, _) => await Load(false);
        NeoLaw.SharedUI.NeoLawWindowTheme.Attach(window); window.ShowDialog();
    }
}
