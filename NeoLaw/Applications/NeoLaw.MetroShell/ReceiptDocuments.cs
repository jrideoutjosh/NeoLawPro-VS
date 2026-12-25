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
internal sealed record ReceiptHistoryRow(long ReceiptNumber, DateOnly ReceiptDate, string ClientName, decimal Total, string Destination, decimal ReversedAmount, decimal RemainingAmount, string Status);
internal sealed record ReceiptDocumentAllocation(string Matter, string Attorney, string Destination, string Purpose, decimal Amount);
internal sealed record ReceiptDocumentInstrument(string Method, decimal Amount, string Payer, bool ThirdParty, string Reference);
internal sealed record PostedReceiptDocument(long ReceiptNumber, DateOnly ReceiptDate, string ClientName, decimal Total,
    ReceiptDocumentAllocation[] Allocations, ReceiptDocumentInstrument[] Instruments, bool TestOnly);
internal sealed record ReceiptBranding(string FirmName, string Address, string Telephone, string? LogoPath = null);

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
    internal static FlowDocument Build(PostedReceiptDocument receipt, ReceiptBranding branding, bool copy)
    {
        if (!receipt.TestOnly || receipt.ReceiptNumber <= 0 || receipt.Total <= 0 || receipt.Allocations is null || receipt.Instruments is null ||
            receipt.Allocations.Length == 0 || receipt.Instruments.Length == 0 || receipt.Allocations.Any(a => a.Amount <= 0) || receipt.Instruments.Any(i => i.Amount <= 0) ||
            receipt.Allocations.Sum(a => a.Amount) != receipt.Total || receipt.Instruments.Sum(i => i.Amount) != receipt.Total)
            throw new InvalidDataException("Invalid posted receipt document.");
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
        void Line(string text, double size = 12, bool bold = false, TextAlignment align = TextAlignment.Left)
        {
            doc.Blocks.Add(new Paragraph(new Run(text))
            {
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(0, 2, 0, 3),
                TextAlignment = align
            });
        }
        Line("TEST COPY — NOT A VALID PAYMENT RECEIPT", 12, true, TextAlignment.Center);
        Line(branding.FirmName, 24, true, TextAlignment.Center);
        if (!string.IsNullOrWhiteSpace(branding.Address)) Line(branding.Address.Replace("/n", "\n"), 11, false, TextAlignment.Center);
        if (!string.IsNullOrWhiteSpace(branding.Telephone)) Line(branding.Telephone, 11, false, TextAlignment.Center);
        Line(copy ? "PAYMENT RECEIPT · COPY" : "PAYMENT RECEIPT", 18, true);
        Line($"Receipt {receipt.ReceiptNumber:000000}     |     {receipt.ReceiptDate:MM/dd/yyyy}", 14, true);
        Line("Client credited: " + receipt.ClientName, 14, true);
        Line("PAYMENT RECEIVED", 12, true);
        foreach (var i in receipt.Instruments)
        {
            Line($"{i.Method}  —  {Money(i.Amount)}", 13, true);
            Line("Received from: " + i.Payer + (i.ThirdParty ? " (third-party payer)" : ""));
            // Only check-like references appear on customer copies.
            if (!string.IsNullOrWhiteSpace(i.Reference) && i.Method is ("Check" or "Money Order" or "Cashier's Check"))
                Line("Reference: " + i.Reference);
        }
        Line("ALLOCATION OF PAYMENT", 12, true);
        foreach (var a in receipt.Allocations)
        {
            Line($"{a.Destination}  —  {Money(a.Amount)}  |  {a.Attorney}", 13, true);
            Line(string.IsNullOrWhiteSpace(a.Matter) ? "Client account — no matter" : a.Matter);
            Line(a.Purpose);
        }
        Line("TOTAL RECEIVED   " + Money(receipt.Total), 22, true, TextAlignment.Right);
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
            var correction = await FinancialCorrections.LoadReceipt(number);
            if (correction.Total != receipt.Total) throw new InvalidDataException("Receipt correction total mismatch.");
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
            if (ReceiptLayouts.IsTrust(receipt)) Option(ReceiptLayout.TrustActivity, "Trust activity sheet");
            var print = new Button { Content = "Print / PDF…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
            var close = new Button { Content = "Close", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
            var status = new TextBlock { Margin = new Thickness(12, 4, 0, 8), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black };
            toolbar.Children.Add(layoutPicker); toolbar.Children.Add(print); toolbar.Children.Add(close);
            var top = new StackPanel(); top.Children.Add(toolbar); top.Children.Add(status);
            DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
            var host = new ContentControl(); panel.Children.Add(host); window.Content = panel;
            FinancialCorrections.BlockViewerPrinting(window);
            bool printBusy = false;
            window.Closing += (_, e) => { if (printBusy) e.Cancel = true; };
            ReceiptLayout CurrentLayout() => (ReceiptLayout)((ComboBoxItem)layoutPicker.SelectedItem).Tag;
            void Render()
            {
                try
                {
                    var layout = CurrentLayout();
                    var document = ReceiptLayouts.Build(receipt, branding, copy, layout, ReceiptLayouts.PreviewSize(layout), out var note);
                    host.Content = document is FixedDocument fixedDoc
                        ? (object)new DocumentViewer { Document = fixedDoc, Zoom = 75 }
                        : new FlowDocumentPageViewer { Document = (FlowDocument)document, Zoom = 75 };
                    status.Text = (correction.ReversedAmount > 0 ? "HISTORICAL ORIGINAL — " + correction.Summary + ". Printing blocked; see Financial Corrections. " : "Test document only. ") + note; print.IsEnabled = !printBusy && correction.ReversedAmount == 0;
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Receipt layout: " + ex.GetType().Name); host.Content = null; print.IsEnabled = false; status.Text = "Layout unavailable; receipt remains posted."; }
            }
            layoutPicker.SelectionChanged += (_, _) => Render();
            layoutPicker.SelectedItem = layoutPicker.Items.OfType<ComboBoxItem>().First(x => (ReceiptLayout)x.Tag == ReceiptLayouts.ReadDefault());
            close.Click += (_, _) => window.Close();
            print.Click += async (_, _) =>
            {
                if (printBusy || correction.ReversedAmount > 0) return;
                printBusy = true; print.IsEnabled = layoutPicker.IsEnabled = close.IsEnabled = false;
                try
                {
                    var layout = CurrentLayout();
                    var dialog = new PrintDialog();
                    if (dialog.ShowDialog() != true) { status.Text = "Print cancelled; receipt unchanged."; return; }
                    correction = await FinancialCorrections.LoadReceipt(number);
                    if (correction.Total != receipt.Total || correction.ReversedAmount > 0) { status.Text = "Historical original — " + correction.Summary + ". Printing blocked."; return; }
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
                    else if (width < 650 || width > 850 || height < 850 || height > 1100) throw new InvalidOperationException("Select portrait letter paper in printer properties.");
                    var document = ReceiptLayouts.Build(receipt, branding, copy, layout, new Size(width, height), out var note);
                    var paginator = document.DocumentPaginator;
                    paginator.PageSize = new Size(width, height);
                    dialog.PrintDocument(paginator, $"NeoLaw TEST {layout} {number:000000}");
                    status.Text = "Print job submitted (not delivery confirmation). " + note;
                }
                catch (InvalidOperationException ex) { status.Text = ex.Message + " Original receipt retained."; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Receipt print: " + ex.GetType().Name); status.Text = "Print not confirmed; original receipt retained. Recheck correction status before retrying."; }
                finally { printBusy = false; layoutPicker.IsEnabled = close.IsEnabled = true; print.IsEnabled = correction.ReversedAmount == 0; }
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
        header.Children.Add(new TextBlock { Text = "Search by receipt number, client, matter, payer, attorney initials, method, destination or YYYY-MM-DD", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        var actions = new WrapPanel();
        var query = new TextBox { Width = 265, MaxLength = 200, Padding = new Thickness(5), Margin = new Thickness(0, 0, 8, 0) };
        Button ButtonFor(string label) => new() { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 0) };
        var search = ButtonFor("Search"); var older = ButtonFor("Older 100"); var preview = ButtonFor("Preview / reprint"); var corrections = ButtonFor("Financial corrections…");
        actions.Children.Add(query); actions.Children.Add(search); actions.Children.Add(older); actions.Children.Add(preview); actions.Children.Add(corrections); header.Children.Add(actions);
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
        void Column(string title, string field, double width, string? format = null)
        { var binding = new Binding(field); if (format is not null) binding.StringFormat = format; list.Columns.Add(new DataGridTextColumn { Header = title, Binding = binding, Width = new DataGridLength(width) }); }
        Column("Receipt", "ReceiptNumber", 85, "000000"); Column("Date", "ReceiptDate", 100, "MM/dd/yyyy"); Column("Client", "ClientName", 230); Column("Account", "Destination", 90); Column("Original", "Total", 100, "C2"); Column("Reversed", "ReversedAmount", 100, "C2"); Column("Remaining", "RemainingAmount", 100, "C2"); Column("Status", "Status", 145);
        panel.Children.Add(list); window.Content = panel;
        ReceiptHistoryRow[] rows = Array.Empty<ReceiptHistoryRow>(); string activeQuery = ""; bool busy = false;
        async Task Load(bool next)
        {
            if (busy) return; busy = true; search.IsEnabled = older.IsEnabled = preview.IsEnabled = corrections.IsEnabled = false;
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
            finally { busy = false; search.IsEnabled = preview.IsEnabled = corrections.IsEnabled = true; older.IsEnabled = rows.Length == 100; }
        }
        search.Click += async (_, _) => await Load(false); older.Click += async (_, _) => await Load(true);
        preview.Click += async (_, _) => { if (busy || list.SelectedItem is not ReceiptHistoryRow row) return; busy = true; try { await OpenReceiptPreviewAsync(row.ReceiptNumber, true, window); } finally { busy = false; } };
        corrections.Click += async (_, _) => { if (busy || list.SelectedItem is not ReceiptHistoryRow row) return; busy = true; try { FinancialCorrections.Show(window, row.ReceiptNumber); } catch (Exception ex) { MessageBox.Show(window, "Correction center unavailable: " + ex.Message, "Financial corrections", MessageBoxButton.OK, MessageBoxImage.Warning); } finally { busy = false; } await Load(false); };
        window.Loaded += async (_, _) => await Load(false);
        NeoLaw.SharedUI.NeoLawWindowTheme.Attach(window); window.ShowDialog();
    }
}
