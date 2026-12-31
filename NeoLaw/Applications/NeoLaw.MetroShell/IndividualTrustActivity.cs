using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Printing;
using System.Text.Json;

namespace NeoLaw.MetroShell;

// Transitional paper worksheet only. No financial writes or controlled issuance.
internal static class IndividualTrustActivity
{
    private static readonly HttpClient Http = new(TickXLogin.CreateProtectedHandler()) { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(20) };
    private static TextBlock Text(string s, double size, bool bold) => new() { Text = s, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black };
    // Transitional default. Future Backstage policy provider replaces this value.
    private static bool TrustOnly => false;
    internal static bool EligibleFund(string fund) => fund == "Trust" || (!TrustOnly && fund == "Operating");
    internal static bool Eligible(PostedReceiptDocument r) => r.Allocations is { Length: > 0 }
        && EligibleFund(r.Allocations[0].Destination) && r.Allocations.All(a => a.Destination == r.Allocations[0].Destination);
    internal static string Heading(PostedReceiptDocument r) => ReceiptLayouts.IsTrust(r)
        ? "Individual Trust Activity Sheet" : "Individual Operating Activity Sheet";
    internal const double BindingMargin = 96, OtherMargin = 48;
    internal static void ValidateGroup(PostedReceiptDocument r, DepositDocument g, bool requireEligibility = true)
    {
        g.Validate();
        var items = g.Items.Where(i => i.ReceiptNumber == r.ReceiptNumber).ToArray();
        if ((requireEligibility && !Eligible(r)) || r.Allocations.Length == 0 || r.Allocations.Any(a => a.Destination != g.Fund) || items.Length == 0 || items.Any(i => i.ReceiptId != r.Correction!.ReceiptId || !r.Instruments.Any(x => x.LineNo == i.LineNo && x.Method == i.Method && x.Amount == i.Amount)))
            throw new InvalidDataException("Receipt and prepared deposit membership mismatch.");
    }
    internal static FlowDocument Build(PostedReceiptDocument r, ReceiptBranding b, Size size, bool reprint, DepositDocument? group = null, bool controlledPacket = false, string? independentDepositDescription = null)
    {
        // Choose the maximum number of usable handwriting rows on a normal single sheet.
        // If even four rows need more pages, keep all details and paginate instead of clipping.
        for (int n = 18; n >= 4; n--)
        {
            var doc = BuildCore(r, b, size, reprint, group, n, controlledPacket, independentDepositDescription);
            var paginator = ((IDocumentPaginatorSource)doc).DocumentPaginator;
            paginator.PageSize = size; paginator.ComputePageCount();
            if (paginator.PageCount == 1) return doc;
        }
        return BuildCore(r, b, size, reprint, group, 12, controlledPacket, independentDepositDescription);
    }
    private static async Task<PostedReceiptDocument> Load(long number, DepositDocument group)
    {
        var r = await Http.GetFromJsonAsync<PostedReceiptDocument>($"/pos/receipt-documents/{number}") ?? throw new InvalidDataException("Receipt unavailable.");
        ReceiptDocumentRenderer.Validate(r); ValidateGroup(r, group);
        if (r.ReceiptNumber != number) throw new InvalidDataException("Receipt identity mismatch.");
        return r;
    }
    internal static void Show(Window owner, DepositDocument group)
    {
        group.Validate(); if (!EligibleFund(group.Fund)) return;
        var numbers = group.Items.Select(i => i.ReceiptNumber).Distinct().OrderBy(n => n).ToArray();
        var win = new Window { Owner = owner, Title = group.GroupLabel + " · Individual Activity Sheets · TEST ONLY", Width = 850, Height = 790, MaxHeight = SystemParameters.WorkArea.Height, MaxWidth = SystemParameters.WorkArea.Width, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White };
        var root = new DockPanel(); var top = new StackPanel { Margin = new Thickness(10) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var actions = new WrapPanel(); top.Children.Add(actions);
        var picker = new ComboBox { ItemsSource = new[] { "All receipts" }.Concat(numbers.Select(n => n.ToString("000000", CultureInfo.InvariantCulture))).ToArray(), Width = 155, Margin = new Thickness(0, 0, 8, 4) }; actions.Children.Add(picker);
        Button Btn(string label) { var b = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) }; actions.Children.Add(b); return b; }
        var print = Btn("Print / PDF worksheets…"); var refresh = Btn("Refresh"); var close = Btn("Close");
        var status = Text("Select a receipt.", 11, false); top.Children.Add(status);
        var viewer = new FlowDocumentPageViewer { Zoom = 75 }; root.Children.Add(viewer); win.Content = root;
        FinancialCorrections.BlockViewerPrinting(win);
        var branding = ReceiptDocumentRenderer.ReadBranding(); PostedReceiptDocument[]? current = null; bool busy = false;
        void Enable() { picker.IsEnabled = refresh.IsEnabled = close.IsEnabled = !busy; print.IsEnabled = !busy && current is { Length: > 0 }; }
        async Task Check()
        {
            current = null; viewer.Document = null;
            if (picker.SelectedIndex < 0) return;
            var selected = picker.SelectedIndex == 0 ? numbers : new[] { numbers[picker.SelectedIndex - 1] };
            var loaded = new System.Collections.Generic.List<PostedReceiptDocument>();
            foreach (long number in selected) loaded.Add(await Load(number, group));
            var result = loaded.ToArray();
            viewer.Document = BuildSet(result, branding, group);
            current = result;
            status.Text = $"{result.Length} receipt worksheet(s) · retain prior handwritten sheets · test only.";
        }
        async Task Run(Func<Task> action) { if (busy) return; busy = true; Enable(); try { await action(); } catch (Exception ex) { current = null; viewer.Document = null; status.Text = "Worksheet unavailable; refresh before retrying. " + ex.Message; } finally { busy = false; Enable(); } }
        picker.SelectionChanged += async (_, _) => await Run(Check); refresh.Click += async (_, _) => await Run(Check);
        win.Loaded += (_, _) => picker.SelectedIndex = 0;
        win.Closing += (_, e) => { if (busy) e.Cancel = true; }; close.Click += (_, _) => win.Close();
        print.Click += async (_, _) => await Run(async () => {
            var previous = current ?? throw new InvalidOperationException("Refresh worksheet first.");
            var dialog = new PrintDialog { UserPageRangeEnabled = false, SelectedPagesEnabled = false, CurrentPageEnabled = false };
            if (dialog.ShowDialog() != true) { status.Text = "Print cancelled."; return; }
            var ticket = dialog.PrintTicket; var caps = dialog.PrintQueue.GetPrintCapabilities(ticket);
            double w = ticket.PageMediaSize?.Width ?? caps.OrientedPageMediaWidth ?? 0, h = ticket.PageMediaSize?.Height ?? caps.OrientedPageMediaHeight ?? 0;
            var area = caps.PageImageableArea;
            if (Math.Abs(w - 816) > 5 || Math.Abs(h - 1056) > 5 || area == null || area.OriginWidth > 48 || area.OriginHeight > 48 || area.OriginWidth + area.ExtentWidth < 768 || area.OriginHeight + area.ExtentHeight < 1008 || ticket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape or PageOrientation.ReversePortrait) throw new InvalidOperationException("Select portrait US Letter.");
            await Check();
            if (current is null || !previous.Select(r => JsonSerializer.Serialize(r with { SnapshotAt = default })).SequenceEqual(current.Select(r => JsonSerializer.Serialize(r with { SnapshotAt = default })))) { status.Text = "Receipt changed. Review refreshed worksheet before printing."; return; }
            var doc = BuildSet(current!, branding, group);
            dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, $"NeoLaw TEST {group.GroupLabel} activity worksheets ({current!.Length} receipts)");
            status.Text = "Print job submitted. Retain any previously completed worksheet.";
        });
        Enable(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(win); win.ShowDialog();
    }
    // Each receipt starts on a fresh physical page. Preserve full receipt details and overflow.
    internal static FlowDocument BuildSet(PostedReceiptDocument[] receipts, ReceiptBranding branding, DepositDocument group)
    {
        if (receipts.Length == 0 || receipts.Select(r => r.ReceiptNumber).Distinct().Count() != receipts.Length)
            throw new InvalidDataException("Invalid worksheet selection.");
        var size = new Size(816, 1056);
        var combined = Build(receipts[0], branding, size, true, group);
        foreach (var receipt in receipts.Skip(1))
        {
            var next = Build(receipt, branding, size, true, group);
            var section = new Section { BreakPageBefore = true, Margin = new Thickness(0), Padding = new Thickness(0) };
            while (next.Blocks.FirstBlock is Block block) { next.Blocks.Remove(block); section.Blocks.Add(block); }
            combined.Blocks.Add(section);
        }
        return combined;
    }
    private static FlowDocument BuildCore(PostedReceiptDocument r, ReceiptBranding b, Size size, bool reprint, DepositDocument? group, int blankRows, bool controlledPacket, string? independentDepositDescription)
    {
        ReceiptDocumentRenderer.Validate(r);
        if (!Eligible(r)) throw new InvalidDataException("Receipt destination is not eligible for activity sheets.");
        if (group is not null) ValidateGroup(r, group);
        if (size.Width < 650 || size.Height < 850) throw new InvalidOperationException("Activity sheets require letter paper in portrait orientation.");
        var doc = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 11, Foreground = Brushes.Black, Background = Brushes.White, PageWidth = size.Width, PageHeight = size.Height, PagePadding = new Thickness(BindingMargin, OtherMargin, OtherMargin, controlledPacket ? OtherMargin + BinderPacket.FooterReserve : OtherMargin), ColumnWidth = size.Width - BindingMargin - OtherMargin };
        void Line(string text, double sz = 11, bool bold = false, double indent = 0, double after = 2, TextAlignment align = TextAlignment.Left)
        {
            var paragraph = new Paragraph
            {
                FontSize = sz,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(indent, 0, 0, after),
                TextAlignment = align,
                LineHeight = sz * 1.22,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            { if (i > 0) paragraph.Inlines.Add(new LineBreak()); paragraph.Inlines.Add(new Run(lines[i])); }
            doc.Blocks.Add(paragraph);
        }
        void SectionHeading(string text) => Line(text, 10, true, after: 2);
        void Gap() => doc.Blocks.Add(new Paragraph(new Run(" ")) { FontSize = 4, LineHeight = 5, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Margin = new Thickness(0) });
        Line(controlledPacket ? "TEST COPY — BINDER PACKET WORKSHEET" : "TEST COPY — INTERNAL WORKSHEET ONLY", 10, true, align: TextAlignment.Center);
        var header = new Grid { Width = size.Width - BindingMargin - OtherMargin };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55) });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55) });
        if (ReceiptLayouts.Logo(b) is ImageSource logo) header.Children.Add(new Image { Source = logo, Width = 45, Height = 45, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        var heading = new StackPanel(); Grid.SetColumn(heading, 1); header.Children.Add(heading);
        foreach (var t in new[] { Text(b.FirmName, 18, true), Text(Heading(r).ToUpperInvariant() + (reprint ? " · REPRINT" : ""), 16, true) }) { t.TextAlignment = TextAlignment.Center; heading.Children.Add(t); }
        doc.Blocks.Add(new BlockUIContainer(header) { Margin = new Thickness(0, 0, 0, 5) });
        Line("Client credited: " + r.ClientName, 14, true);
        Line($"Receipt {r.ReceiptNumber:000000}  |  Received {r.ReceiptDate:MM/dd/yyyy}", 11, true);
        Line("Posted by: " + r.Actor + " | Status as of: " + r.AsOf, 10);
        if (r.Corrected) Line(r.Title + " — receipt activity at snapshot; not a current client ledger", 12, true);
        Line(independentDepositDescription ?? (group is null ? "Bank deposit date: ________________   Deposit group(s): __________________" :
            $"Selected prepared group: {group.GroupLabel} · Intended date: {group.DepositDate:MM/dd/yyyy} · Actual bank date: __________"));
        if (group is not null) Line("Group membership: instrument line(s) " + string.Join(", ", group.Items.Where(i => i.ReceiptNumber == r.ReceiptNumber).Select(i => i.LineNo)) + ". Worksheet covers the entire receipt, not just this group.", 10);
        Line("Retain any previously completed worksheet. Do not copy or count its activity twice.", 10, true);
        Gap();
        SectionHeading("ORIGINAL INSTRUMENTS");
        foreach (var i in r.Instruments)
            Line($"{i.LineNo}. {i.Method}: {ReceiptDocumentRenderer.Money(i.Amount)}  |  Payer: {i.Payer}" + (i.ThirdParty ? " (third-party)" : "") + (string.IsNullOrWhiteSpace(i.Reference) ? "" : "  |  Ref: " + i.Reference)
                + (r.Corrected ? "  |  " + ReceiptDocumentRenderer.InstrumentStatus(r, i.LineNo) : ""), indent: 12);
        Gap();
        SectionHeading("PAYMENT ALLOCATIONS");
        foreach (var a in r.Allocations)
            Line($"{a.Attorney}  |  {ReceiptDocumentRenderer.Money(a.Amount)}  |  {a.Matter}\n{a.Purpose}"
                + (r.Corrected ? "  |  Remaining: " + ReceiptDocumentRenderer.Money(ReceiptDocumentRenderer.Remaining(r, a.LineNo)) : ""), indent: 12);
        if (r.Corrected)
        {
            Gap();
            SectionHeading("RECORDED CORRECTIONS");
            foreach (var e in r.Correction!.Events) Line(ReceiptDocumentRenderer.EventLabel(e), 10, indent: 12);
            Line("Reversed: " + ReceiptDocumentRenderer.Money(r.Correction.ReversedAmount)
                + "  |  Remaining receipt-stage credit: " + ReceiptDocumentRenderer.Money(r.Correction.RemainingAmount), 11, true);
            Line("Receipt-stage reversals are not bank disbursements. Reconcile actual bank and client balances separately.", 10);
        }
        Gap();
        Line("ORIGINAL " + r.Allocations[0].Destination.ToUpperInvariant() + " RECEIPT: " + ReceiptDocumentRenderer.Money(r.Total), 13, true, align: TextAlignment.Right);
        Line("Starting receipt-stage credit: " + ReceiptDocumentRenderer.Money(r.Correction!.RemainingAmount), 11, true, align: TextAlignment.Right);
        Line("Subsequent activity — record only activity attributable to this receipt; reconcile to client ledger.", 10);
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 5, 0, 5) };
        double tableWidth = size.Width - BindingMargin - OtherMargin - 4;
        foreach (var fraction in new[] { .12, .40, .15, .17, .16 }) table.Columns.Add(new TableColumn { Width = new GridLength(tableWidth * fraction, GridUnitType.Pixel) });
        var activityRows = new TableRowGroup(); table.RowGroups.Add(activityRows);
        void Row(string[] values, bool header = false)
        {
            var row = new TableRow(); activityRows.Rows.Add(row);
            for (int col = 0; col < values.Length; col++) row.Cells.Add(new TableCell(new Paragraph(new Run(values[col])) { Margin = new Thickness(3, 0, 3, 0), TextAlignment = col >= 2 ? (header ? TextAlignment.Center : TextAlignment.Right) : TextAlignment.Left, LineHeight = 14, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Padding = new Thickness(0, 0, 0, values.All(string.IsNullOrWhiteSpace) ? 12 : 3), FontSize = 11, FontWeight = header ? FontWeights.Bold : FontWeights.Normal }) { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(.5), Padding = new Thickness(0), Background = header ? Brushes.WhiteSmoke : Brushes.White });
        }
        Row(new[] { "Date", "Activity / payee / reference", "Credit", "Debit / reversal", "Balance" }, true);
        Row(new[] { r.ReceiptDate.ToString("MM/dd/yy", CultureInfo.InvariantCulture), "Original receipt", ReceiptDocumentRenderer.Money(r.Total), "", ReceiptDocumentRenderer.Money(r.Total) });
        if (r.Corrected)
        {
            // Do not represent receipt-stage reversals as actual bank disbursements or ledger balances.
            decimal balance = r.Total;
            foreach (var e in r.Correction!.Events.OrderBy(e => e.RecordedAt).ThenBy(e => e.CorrectionId))
            {
                balance -= e.Amount;
                Row(new[] { e.EffectiveDate.ToString("MM/dd/yy", CultureInfo.InvariantCulture), $"Receipt correction #{e.CorrectionId} — {e.Kind} (not bank disbursement)", "", ReceiptDocumentRenderer.Money(e.Amount), ReceiptDocumentRenderer.Money(balance) });
            }
        }
        for (int n = 0; n < blankRows; n++) Row(new[] { " ", " ", " ", " ", " " });
        doc.Blocks.Add(table);
        Line(ReceiptLayouts.IsTrust(r) ? "Activity types: filing fee · service fee · attorney draw · refund · other." : "Operating worksheet: record applicable payment activity; not a trust ledger.", 10);
        Line("Notes: __________________________________________________________________");
        Line("_________________________________________________________________________");
        Line("Entered by: ______________________   Reviewed by: ______________________");
        Line($"NeoLaw · Receipt {r.ReceiptNumber:000000} · Worksheet balance only; not current client ledger or bank balance", 10);
        return doc;
    }
}
