using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NeoLaw.MetroShell;

internal static class IndependentBinderRenderer
{
    private const double W = 816, H = 1056, L = 96, M = 48, BodyWidth = W - L - M, Bottom = H - M - BinderPacket.FooterReserve;
    private static readonly Size Letter = new(W, H);
    private static bool Physical(string method) => method is "Cash" or "Check" or "Money Order" or "Cashier's Check";
    private static string Money(decimal n) => ReceiptDocumentRenderer.Money(n);
    internal static DailyBinderReceipt[] Validate(DailyBinderSnapshot s, DateTimeOffset at)
    {
        if (s is null || s.SchemaVersion != 1 || s.DocumentType != IndependentBinderIssuance.Type || s.ActivitySheetPolicy != "trust_and_operating" || s.Receipts is not { Length: > 0 } || at == default || s.Receipts.Any(x => x is null || x.Receipt is null || x.DepositLinks is null || x.ReceiptId <= 0 || x.Fund is not ("Trust" or "Operating")))
            throw new InvalidDataException("Invalid daily binder snapshot.");
        if (s.Receipts.Select(x => x.ReceiptId).Distinct().Count() != s.Receipts.Length || s.Receipts.Select(x => x.Receipt.ReceiptNumber).Distinct().Count() != s.Receipts.Length)
            throw new InvalidDataException("Duplicate receipt membership.");
        var result = s.Receipts.Select(x => x with { Receipt = x.Receipt with { SnapshotAt = at } }).OrderByDescending(x => x.Fund, StringComparer.Ordinal).ThenBy(x => x.Receipt.ReceiptNumber).ToArray();
        foreach (var x in result)
        {
            var r = x.Receipt; ReceiptDocumentRenderer.Validate(r);
            if (!IndividualTrustActivity.Eligible(r) || r.Correction is null || r.Correction.ReceiptId != x.ReceiptId || r.Allocations.Any(a => a.Destination != x.Fund) || x.DepositLinks.Any(l => l is null || l.GroupId <= 0 || l.LineNo <= 0 || l.DepositDate < r.ReceiptDate || l.Fund != x.Fund || !r.Instruments.Any(i => i.LineNo == l.LineNo && Physical(i.Method))) || x.DepositLinks.Select(l => l.LineNo).Distinct().Count() != x.DepositLinks.Length)
                throw new InvalidDataException("Receipt/deposit association mismatch.");
            foreach (var i in r.Instruments.Where(i => Physical(i.Method)))
                if (!x.DepositLinks.Any(l => l.LineNo == i.LineNo) && !r.Correction.Instruments.Any(c => c.LineNo == i.LineNo && c.Reversed))
                    throw new InvalidDataException("Unprepared physical instrument in binder.");
        }
        if (result.SelectMany(x => x.DepositLinks).GroupBy(l => l.GroupId).Any(g => g.Select(l => (l.Fund, l.DepositDate)).Distinct().Count() != 1)) throw new InvalidDataException("Inconsistent deposit group details.");
        return result;
    }
    private sealed record Line(DailyBinderReceipt Entry, ReceiptDocumentInstrument Instrument, DailyDepositLink? Link, bool Reversed)
    {
        public string Section => Link is not null ? $"{Entry.Fund} — prepared {Link.Label} · {Link.DepositDate:MM/dd/yyyy}" : Physical(Instrument.Method) ? $"{Entry.Fund} — reversed physical instruments, not deposited" : $"{Entry.Fund} — electronic payments (not physical deposit)";
    }
    private sealed record Sheet(FlowDocument Doc, DocumentPaginator Paginator, DocumentPage Page, long ReceiptNumber);
    private static TextBlock Text(string text, double size = 11, bool bold = false, TextAlignment align = TextAlignment.Left) => new()
    { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, FontFamily = new FontFamily("Segoe UI"), Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap, TextAlignment = align, Margin = new Thickness(0, 2, 0, 2) };
    private static Grid Row(string[] values, bool header = false)
    {
        var row = new Grid { Width = BodyWidth, Background = header ? Brushes.Gainsboro : Brushes.White };
        double[] widths = [84, 210, 143, 145, 90];
        for (int n = 0; n < widths.Length; n++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[n]) });
            var cell = new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(n == 0 ? .5 : 0, .5, .5, .5), Padding = new Thickness(3), Child = Text(values[n], 10, header, n == 4 ? TextAlignment.Right : TextAlignment.Left) };
            Grid.SetColumn(cell, n); row.Children.Add(cell);
        }
        return row;
    }
    private static double HeightOf(FrameworkElement e) { e.Measure(new Size(BodyWidth, double.PositiveInfinity)); return e.DesiredSize.Height; }
    private static void Place(FixedPage page, UIElement e, double y) { FixedPage.SetLeft(e, L); FixedPage.SetTop(e, y); page.Children.Add(e); }
    private static void Add(FixedDocument doc, FixedPage page) { var c = new PageContent(); ((IAddChild)c).AddChild(page); doc.Pages.Add(c); }
    private static FixedPage Page() => new() { Width = W, Height = H, Background = Brushes.White };
    private static string Describe(DailyBinderReceipt e)
    {
        var links = e.DepositLinks.GroupBy(x => (x.Label, x.DepositDate)).Select(g => $"{g.Key.Label} · intended {g.Key.DepositDate:MM/dd/yyyy} · line(s) {string.Join(", ", g.Select(x => x.LineNo))}").ToArray();
        return (links.Length > 0 ? "Prepared deposit association(s): " + string.Join("; ", links) + ". Actual bank date: __________" : "No physical deposit association in packet snapshot.") + (e.Receipt.Instruments.Any(i => !Physical(i.Method)) ? " Electronic payments excluded from physical deposit." : "");
    }
    internal static async Task<FixedDocument> BuildAsync(DailyBinderSnapshot snapshot, ReceiptBranding branding, DateTimeOffset at, long? packetId, DailyBinderIssue? issue = null, Action<int, int>? progress = null)
    {
        if (issue is not null && (issue.PacketId != packetId || issue.Snapshot != snapshot || issue.DocumentType != IndependentBinderIssuance.Type)) throw new InvalidDataException("Binder issuance mismatch.");
        await Dispatcher.Yield(DispatcherPriority.Background);
        var entries = Validate(snapshot, at);
        string label = packetId is long id ? $"BP-{id:000000}" : "NEW PACKET";
        var lines = entries.SelectMany(e => e.Receipt.Instruments.Select(i => new Line(e, i, e.DepositLinks.SingleOrDefault(l => l.LineNo == i.LineNo), e.Receipt.Correction!.Instruments.Single(c => c.LineNo == i.LineNo).Reversed))).ToArray();
        var sections = lines.GroupBy(x => x.Section).OrderByDescending(g => g.First().Entry.Fund, StringComparer.Ordinal).ThenBy(g => g.First().Link is null ? 1 : 0).ThenBy(g => g.First().Link?.GroupId ?? 0).ThenBy(g => g.Key, StringComparer.Ordinal).ToArray();
        var doc = new FixedDocument(); doc.DocumentPaginator.PageSize = Letter;
        var itemPages = new List<FixedPage>();
        FixedPage current = Page(); StackPanel panel = null!;
        void Start()
        {
            current = Page(); panel = new StackPanel { Width = BodyWidth };
            panel.Children.Add(Text(issue is null ? "TEST COPY — PREVIEW — NOT ISSUED" : "TEST COPY — CONTROLLED DAILY BINDER", 10, true, TextAlignment.Center));
            var head = new Grid(); head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) }); head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            if (ReceiptLayouts.Logo(branding) is ImageSource logo) head.Children.Add(new Image { Source = logo, Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Stretch = Stretch.Uniform });
            var title = new StackPanel(); Grid.SetColumn(title, 1); head.Children.Add(title);
            title.Children.Add(Text(branding.FirmName, 18, true, TextAlignment.Center)); title.Children.Add(Text("RECEIPTS & DEPOSIT ITEMIZATION", 14, true, TextAlignment.Center)); panel.Children.Add(head);
            panel.Children.Add(Text($"{label} · Snapshot: {at.ToLocalTime():MM/dd/yyyy HH:mm zzz} · {entries.Length} receipts", 11, true));
            panel.Children.Add(Text("Receipt amounts included in this packet only; not bank settlement, complete deposit totals or current client ledger balances.", 10));
            Place(current, panel, M); itemPages.Add(current);
        }
        void Fit(FrameworkElement e)
        {
            if (M + HeightOf(panel) + HeightOf(e) > Bottom - 4) Start();
            if (M + HeightOf(panel) + HeightOf(e) > Bottom - 4) throw new InvalidDataException("Itemization row exceeds page height.");
            panel.Children.Add(e);
        }
        StackPanel SectionHeader(string name)
        {
            var h = new StackPanel { Width = BodyWidth };
            h.Children.Add(Text(name, 11, true));
            h.Children.Add(Row(["Receipt / line", "Client / payer", "Attorney / staff", "Method / reference", "Amount"], true));
            return h;
        }
        Start();
        foreach (var section in sections)
        {
            bool first = true;
            foreach (var line in section.OrderBy(x => x.Entry.Receipt.ReceiptNumber).ThenBy(x => x.Instrument.LineNo))
            {
                var r = line.Entry.Receipt; var i = line.Instrument;
                var row = Row([$"{r.ReceiptNumber:000000}/{i.LineNo}\n{r.ReceiptDate:MM/dd/yy}", r.ClientName + (i.ThirdParty ? "\nPayer: " + i.Payer : ""), string.Join(", ", r.Allocations.Select(a => a.Attorney).Distinct()) + "\nPosted: " + r.Actor, i.Method + (string.IsNullOrWhiteSpace(i.Reference) ? "" : "\nRef: " + i.Reference) + (line.Reversed ? "\nREVERSED" : ""), Money(i.Amount)]);
                var header = SectionHeader(line.Section);
                if (M + HeightOf(panel) + HeightOf(row) + (first ? HeightOf(header) : 0) > Bottom - 4) { Start(); first = true; }
                if (M + HeightOf(panel) + HeightOf(row) + (first ? HeightOf(header) : 0) > Bottom - 4) throw new InvalidDataException("Itemization row exceeds page height.");
                if (first) { panel.Children.Add(header); first = false; }
                panel.Children.Add(row);
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
            Fit(Text($"{section.Key} — subtotal (original): {Money(section.Sum(x => x.Instrument.Amount))} · Reversed: {Money(section.Where(x => x.Reversed).Sum(x => x.Instrument.Amount))}", 11, true, TextAlignment.Right));
        }
        var summary = new StackPanel { Width = BodyWidth };
        summary.Children.Add(Text("PACKET TOTALS", 13, true));
        foreach (var fund in entries.GroupBy(e => e.Fund))
            summary.Children.Add(Text($"{fund.Key} original receipts: {Money(fund.Sum(e => e.Receipt.Total))} · Reversed: {Money(fund.Sum(e => e.Receipt.Correction!.ReversedAmount))}", 11, false, TextAlignment.Right));
        summary.Children.Add(Text("Prepared physical instruments included: " + Money(lines.Where(x => x.Link is not null).Sum(x => x.Instrument.Amount)), 11, false, TextAlignment.Right));
        summary.Children.Add(Text("Electronic payments included: " + Money(lines.Where(x => !Physical(x.Instrument.Method)).Sum(x => x.Instrument.Amount)), 11, false, TextAlignment.Right));
        summary.Children.Add(Text("Reversed physical instruments without deposit: " + Money(lines.Where(x => Physical(x.Instrument.Method) && x.Link is null).Sum(x => x.Instrument.Amount)), 11, false, TextAlignment.Right));
        summary.Children.Add(Text("TOTAL ORIGINAL RECEIPTS: " + Money(entries.Sum(e => e.Receipt.Total)), 15, true, TextAlignment.Right));
        summary.Children.Add(Text("Total reversals: " + Money(entries.Sum(e => e.Receipt.Correction!.ReversedAmount)), 11, false, TextAlignment.Right));
        summary.Children.Add(Text("UNREVERSED RECEIPT-STAGE CREDIT: " + Money(entries.Sum(e => e.Receipt.Correction!.RemainingAmount)), 13, true, TextAlignment.Right));
        summary.Children.Add(Text("Retain existing handwritten worksheets. Historical reprints reproduce the original financial snapshot; later corrections are not included.", 10));
        Fit(summary);
        var sheets = new List<Sheet>();
        int completed = 0;
        foreach (var e in entries)
        {
            progress?.Invoke(completed, entries.Length);
            await Dispatcher.Yield(DispatcherPriority.Background);
            var flow = IndividualTrustActivity.Build(e.Receipt, branding, Letter, issue is { IssuanceNo: > 1 }, controlledPacket: true, independentDepositDescription: Describe(e));
            var paginator = ((IDocumentPaginatorSource)flow).DocumentPaginator; paginator.PageSize = Letter; paginator.ComputePageCount();
            if (!paginator.IsPageCountValid || paginator.PageCount < 1) throw new InvalidDataException("Worksheet pagination unavailable.");
            for (int i = 0; i < paginator.PageCount; i++)
            {
                var pg = paginator.GetPage(i);
                if (pg == DocumentPage.Missing || pg.Visual is null || Math.Abs(pg.Size.Width - W) > .5 || Math.Abs(pg.Size.Height - H) > .5) throw new InvalidDataException("Invalid worksheet page.");
                sheets.Add(new Sheet(flow, paginator, pg, e.Receipt.ReceiptNumber));
            }
            completed++;
        }
        progress?.Invoke(completed, entries.Length);
        await Dispatcher.Yield(DispatcherPriority.Background);
        int total = itemPages.Count + sheets.Count, number = 0;
        void Footer(FixedPage page, string context)
        {
            var footer = Text((issue is null ? $"PREVIEW — NOT ISSUED · {label}" : $"CONTROLLED DAILY BINDER · {label} · REV-{issue.RevisionNo:000} · ISS-{issue.IssuanceNo:000}\nIssued by: {issue.StaffName} · {issue.IssuedAt.ToLocalTime():MM/dd/yyyy HH:mm:ss zzz}") + $"\n{context} · Page {++number} of {total}", 10, false, TextAlignment.Center);
            footer.Width = BodyWidth; if (HeightOf(footer) > BinderPacket.FooterReserve - 8) throw new InvalidDataException("Footer exceeds printable area.");
            Place(page, footer, Bottom + 4); Add(doc, page);
        }
        foreach (var pg in itemPages) Footer(pg, "Itemization");
        foreach (var sheet in sheets)
        {
            var pg = Page(); var body = new Rectangle { Width = W, Height = H, Tag = sheet, Fill = new VisualBrush(sheet.Page.Visual) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, W, H), ViewportUnits = BrushMappingMode.RelativeToBoundingBox, Viewport = new Rect(0, 0, 1, 1), Stretch = Stretch.Fill, TileMode = TileMode.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top } };
            FixedPage.SetLeft(body, 0); FixedPage.SetTop(body, 0); pg.Children.Add(body); Footer(pg, $"Receipt {sheet.ReceiptNumber:000000}");
            await Dispatcher.Yield(DispatcherPriority.Background);
        }
        return doc;
    }
}
