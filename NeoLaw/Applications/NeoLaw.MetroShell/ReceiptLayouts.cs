using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NeoLaw.MetroShell;

internal enum ReceiptLayout { HalfLetter, DualLetter, FullLetter, Thermal80, Thermal58, TrustActivity }

// Dimensions are WPF device-independent units (96/inch), not printer pixels.
internal static class ReceiptLayouts
{
    internal static bool IsThermal(ReceiptLayout layout) => layout is ReceiptLayout.Thermal80 or ReceiptLayout.Thermal58;
    internal static Size PreviewSize(ReceiptLayout layout) => new(IsThermal(layout) ? (layout == ReceiptLayout.Thermal80 ? 80 : 58) * 96 / 25.4 : 816, IsThermal(layout) ? 720 : 1056);
    internal static bool IsTrust(PostedReceiptDocument r) => r.Allocations.Length > 0 && r.Allocations.All(a => a.Destination == "Trust");
    internal static ReceiptLayout ReadDefault()
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell", "receipt-layout.txt");
            if (File.Exists(path) && Enum.TryParse<ReceiptLayout>(File.ReadAllText(path).Trim(), true, out var layout) && Enum.IsDefined(layout) && layout != ReceiptLayout.TrustActivity) return layout;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return ReceiptLayout.HalfLetter;
    }
    internal static ImageSource? Logo(ReceiptBranding branding)
    {
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell");
            var path = string.IsNullOrWhiteSpace(branding.LogoPath) ? Path.Combine(root, "branding", "receipt-logo.png") : Path.Combine(root, branding.LogoPath);
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            var bitmap = new BitmapImage();
            bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Receipt logo unavailable: " + ex.GetType().Name); return null; }
    }
    private static string Address(ReceiptBranding b) => (b.Address ?? "").Replace("/n", "\n");
    private static TextBlock Text(string? s, double size = 12, bool bold = false) => new()
    {
        Text = s ?? "",
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = Brushes.Black,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 2)
    };
    private static void Rule(Panel p) => p.Children.Add(new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 0, 0, 0.65), Margin = new Thickness(0, 3, 0, 4) });
    private static void Pair(Panel panel, string label, string value, double size = 12, bool bold = false)
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = Text(label, size, bold); left.Margin = new Thickness(0, 0, 10, 2);
        var right = Text(value, size, bold); right.TextAlignment = TextAlignment.Right; Grid.SetColumn(right, 1);
        grid.Children.Add(left); grid.Children.Add(right); panel.Children.Add(grid);
    }
    private static StackPanel Compact(PostedReceiptDocument r, ReceiptBranding b, bool reprint, string designation, bool historical)
    {
        var p = new StackPanel { Background = Brushes.White };
        var warning = Text("TEST COPY — NOT A VALID PAYMENT RECEIPT", 10, true); warning.TextAlignment = TextAlignment.Center; p.Children.Add(warning);
        var header = new Grid(); header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) }); header.ColumnDefinitions.Add(new ColumnDefinition()); header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        if (Logo(b) is ImageSource logo) header.Children.Add(new Image { Source = logo, Width = 58, Height = 58, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        var center = new StackPanel(); Grid.SetColumn(center, 1); header.Children.Add(center);
        foreach (var t in new[] { Text(b.FirmName, 19, true), Text(Address(b), 11), Text(b.Telephone, 11) }) { t.TextAlignment = TextAlignment.Center; center.Children.Add(t); }
        p.Children.Add(header); Rule(p);
        Pair(p, ReceiptDocumentRenderer.TitleFor(r, historical) + " · " + designation + (reprint ? " · REPRINT" : ""), $"{r.ReceiptNumber:000000}  |  {r.ReceiptDate:MM/dd/yyyy}", 13, true);
        p.Children.Add(Text("Client credited: " + r.ClientName, 13, true));
        p.Children.Add(Text("Posted by: " + r.Actor, 11));
        if (historical) p.Children.Add(Text("SUPERSEDED — HISTORICAL ORIGINAL — NOT PRINTABLE", 11, true));
        Rule(p);
        p.Children.Add(Text(r.Corrected && !historical ? "ORIGINAL PAYMENT INSTRUMENTS" : "PAYMENT RECEIVED", 10, true));
        foreach (var i in r.Instruments)
        {
            Pair(p, i.Method, ReceiptDocumentRenderer.Money(i.Amount), 12, true);
            if (r.Corrected && !historical) p.Children.Add(Text(ReceiptDocumentRenderer.InstrumentStatus(r, i.LineNo), 10, true));
            p.Children.Add(Text("Received from: " + i.Payer + (i.ThirdParty ? " (third-party payer)" : ""), 11));
            if (!string.IsNullOrWhiteSpace(i.Reference) && i.Method is ("Check" or "Money Order" or "Cashier's Check")) p.Children.Add(Text("Reference: " + i.Reference, 11));
        }
        Rule(p); p.Children.Add(Text("ALLOCATION OF PAYMENT", 10, true));
        foreach (var a in r.Allocations)
        {
            Pair(p, a.Destination + " · " + a.Attorney, ReceiptDocumentRenderer.Money(a.Amount), 12, true);
            p.Children.Add(Text(string.IsNullOrWhiteSpace(a.Matter) ? "Client account — no matter" : a.Matter, 11));
            if (!string.IsNullOrWhiteSpace(a.Purpose)) p.Children.Add(Text(a.Purpose, 11));
            if (r.Corrected && !historical) Pair(p, "Remaining allocation credit", ReceiptDocumentRenderer.Money(ReceiptDocumentRenderer.Remaining(r, a.LineNo)), 11);
        }
        Rule(p); Pair(p, r.Corrected ? "ORIGINAL TOTAL" : "TOTAL RECEIVED", ReceiptDocumentRenderer.Money(r.Total), 19, true);
        if (r.Corrected && !historical)
        {
            Pair(p, "Reversed", ReceiptDocumentRenderer.Money(r.Correction!.ReversedAmount), 13, true);
            Pair(p, "REMAINING RECEIPT CREDIT", ReceiptDocumentRenderer.Money(r.Correction.RemainingAmount), 16, true);
            foreach (var e in r.Correction.Events) p.Children.Add(Text(ReceiptDocumentRenderer.EventLabel(e), 11));
            p.Children.Add(Text("Correction of original receipt; no new payment. Remaining credit is not the current trust balance.", 10));
        }
        p.Children.Add(Text("Status as of: " + r.AsOf, 9));
        p.Children.Add(Text("Acknowledgment of receipt only; not confirmation of bank settlement.", 10));
        return p;
    }
    private static void AddPage(FixedDocument doc, Size size, params (UIElement element, double x, double y)[] elements)
    {
        var page = new FixedPage { Width = size.Width, Height = size.Height, Background = Brushes.White };
        foreach (var e in elements) { FixedPage.SetLeft(e.element, e.x); FixedPage.SetTop(e.element, e.y); page.Children.Add(e.element); }
        var content = new PageContent(); ((System.Windows.Markup.IAddChild)content).AddChild(page); doc.Pages.Add(content);
    }
    private static bool Fits(FrameworkElement e, double width, double height)
    {
        e.Width = width; e.Measure(new Size(width, double.PositiveInfinity)); return e.DesiredSize.Height <= height;
    }
    internal static IDocumentPaginatorSource Build(PostedReceiptDocument r, ReceiptBranding b, bool reprint, ReceiptLayout layout, Size size, out string note, bool historical = false)
    {
        // Reuse the tested authoritative-data validation before building any format.
        ReceiptDocumentRenderer.Validate(r);
        if (!double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width < 150 || size.Height < 150) throw new InvalidOperationException("Unsupported printable area.");
        note = "";
        if (layout == ReceiptLayout.TrustActivity)
        {
            if (!IsTrust(r)) throw new InvalidOperationException("Trust activity sheets require a Trust receipt.");
            return TrustSheet(r, b, size, reprint);
        }
        if (IsThermal(layout)) return Flow(r, b, reprint, "CLIENT COPY", size, true, historical);
        var fixedDoc = new FixedDocument(); fixedDoc.DocumentPaginator.PageSize = size;
        double margin = 32, width = size.Width - 2 * margin, half = size.Height / 2;
        if (width < 400) throw new InvalidOperationException("Letter receipt requires a letter-width printable area.");
        var client = Compact(r, b, reprint, "CLIENT COPY", historical);
        var office = Compact(r, b, reprint, "OFFICE COPY", historical);
        if (layout == ReceiptLayout.HalfLetter && Fits(client, width, half - 2 * margin))
        { AddPage(fixedDoc, size, (client, margin, margin)); return fixedDoc; }
        if (layout == ReceiptLayout.DualLetter && Fits(client, width, half - 2 * margin) && Fits(office, width, half - 2 * margin))
        {
            var cut = new TextBlock { Text = "✂  ------------------------------------------------------------", Foreground = Brushes.Gray, Width = width, TextAlignment = TextAlignment.Center, FontSize = 10 };
            AddPage(fixedDoc, size, (client, margin, margin), (cut, margin, half - 8), (office, margin, half + margin)); return fixedDoc;
        }
        if (layout != ReceiptLayout.FullLetter) note = layout == ReceiptLayout.DualLetter ? "Separate pages required for client and office copies." : "Full-page layout used because of document length.";
        if (Fits(client, width, size.Height - 2 * margin) && (layout != ReceiptLayout.DualLetter || Fits(office, width, size.Height - 2 * margin)))
        {
            AddPage(fixedDoc, size, (client, margin, margin));
            if (layout == ReceiptLayout.DualLetter) AddPage(fixedDoc, size, (office, margin, margin));
            return fixedDoc;
        }
        note = layout == ReceiptLayout.DualLetter ? "Separate, multi-page copies required because of document length." : "Multiple pages required because of document length.";
        var flow = Flow(r, b, reprint, "CLIENT COPY", size, false, historical);
        if (layout == ReceiptLayout.DualLetter)
        {
            var other = Flow(r, b, reprint, "OFFICE COPY", size, false, historical);
            var section = new Section { BreakPageBefore = true };
            while (other.Blocks.FirstBlock is Block block) { other.Blocks.Remove(block); section.Blocks.Add(block); }
            flow.Blocks.Add(section);
        }
        return flow;
    }
    private static FlowDocument Flow(PostedReceiptDocument r, ReceiptBranding b, bool reprint, string designation, Size size, bool thermal, bool historical)
    {
        var doc = ReceiptDocumentRenderer.Build(r, b, reprint, historical);
        double pad = thermal ? 8 : 32;
        doc.PageWidth = size.Width; doc.PageHeight = size.Height; doc.PagePadding = new Thickness(pad); doc.ColumnWidth = size.Width - 2 * pad;
        doc.FontSize = thermal ? 10 : 12;
        var blocks = doc.Blocks.OfType<Paragraph>().ToArray();
        foreach (var p in blocks)
        {
            p.Margin = new Thickness(0, 1, 0, 2);
            if (thermal) p.FontSize = Math.Min(p.FontSize, p.FontSize >= 20 ? 15 : 11);
        }
        // Insert logo as its own safe-sized block; in compact letter format it is upper left in the header grid.
        if (Logo(b) is ImageSource logo)
        {
            var image = new Image { Source = logo, Width = thermal ? 32 : 58, Height = thermal ? 32 : 58, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            doc.Blocks.InsertAfter(doc.Blocks.FirstBlock, new BlockUIContainer(image) { Margin = new Thickness(0) });
        }
        var title = blocks.First(p => new TextRange(p.ContentStart, p.ContentEnd).Text.StartsWith(ReceiptDocumentRenderer.TitleFor(r, historical), StringComparison.Ordinal));
        title.Inlines.Clear(); title.Inlines.Add(new Run(ReceiptDocumentRenderer.TitleFor(r, historical) + " · " + designation + (reprint ? " · REPRINT" : "")));
        return doc;
    }
    private static FlowDocument TrustSheet(PostedReceiptDocument r, ReceiptBranding b, Size size, bool reprint)
    {
        if (size.Width < 650 || size.Height < 850) throw new InvalidOperationException("Trust activity sheets require letter paper in portrait orientation.");
        var doc = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = Brushes.Black, Background = Brushes.White, PageWidth = size.Width, PageHeight = size.Height, PagePadding = new Thickness(32), ColumnWidth = size.Width - 64 };
        void Line(string text, double sz = 12, bool bold = false) => doc.Blocks.Add(new Paragraph(new Run(text)) { FontSize = sz, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, 3) });
        Line("TEST COPY — INTERNAL WORKSHEET ONLY", 10, true);
        var header = new Grid { Width = size.Width - 64 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55) });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55) });
        if (Logo(b) is ImageSource logo) header.Children.Add(new Image { Source = logo, Width = 45, Height = 45, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        var heading = new StackPanel(); Grid.SetColumn(heading, 1); header.Children.Add(heading);
        foreach (var t in new[] { Text(b.FirmName, 18, true), Text("TRUST ACTIVITY SHEET" + (reprint ? " · REPRINT" : ""), 17, true) }) { t.TextAlignment = TextAlignment.Center; heading.Children.Add(t); }
        doc.Blocks.Add(new BlockUIContainer(header) { Margin = new Thickness(0, 0, 0, 5) });
        Line($"Receipt {r.ReceiptNumber:000000}  |  Received {r.ReceiptDate:MM/dd/yyyy}", 12, true);
        Line("Client credited: " + r.ClientName, 13, true);
        Line("Posted by: " + r.Actor + " | Status as of: " + r.AsOf, 10);
        if (r.Corrected) Line(r.Title + " — current receipt activity; not a current trust ledger", 12, true);
        Line("Bank deposit date: ________________   Deposit group: __________________");
        Line("ORIGINAL INSTRUMENTS", 10, true);
        foreach (var i in r.Instruments)
            Line($"{i.LineNo}. {i.Method}: {ReceiptDocumentRenderer.Money(i.Amount)}  |  Payer: {i.Payer}" + (i.ThirdParty ? " (third-party)" : "") + (string.IsNullOrWhiteSpace(i.Reference) ? "" : "  |  Ref: " + i.Reference)
                + (r.Corrected ? "  |  " + ReceiptDocumentRenderer.InstrumentStatus(r, i.LineNo) : ""));
        foreach (var a in r.Allocations)
            Line($"{a.Attorney}  |  {ReceiptDocumentRenderer.Money(a.Amount)}  |  {a.Matter}  |  {a.Purpose}"
                + (r.Corrected ? "  |  Remaining: " + ReceiptDocumentRenderer.Money(ReceiptDocumentRenderer.Remaining(r, a.LineNo)) : ""));
        if (r.Corrected)
        {
            Line("RECORDED CORRECTIONS", 10, true);
            foreach (var e in r.Correction!.Events) Line(ReceiptDocumentRenderer.EventLabel(e), 10);
            Line("Reversed: " + ReceiptDocumentRenderer.Money(r.Correction.ReversedAmount)
                + "  |  Remaining receipt-stage credit: " + ReceiptDocumentRenderer.Money(r.Correction.RemainingAmount), 11, true);
            Line("Receipt-stage reversals are not bank disbursements. Reconcile actual bank and client balances separately.", 10);
        }
        Line("ORIGINAL TRUST RECEIPT: " + ReceiptDocumentRenderer.Money(r.Total), 15, true);
        Line("Subsequent activity — record only activity attributable to this receipt; reconcile to client ledger.", 10);
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 5, 0, 5) };
        double tableWidth = size.Width - 64 - 4;
        foreach (var fraction in new[] { .12, .40, .15, .17, .16 }) table.Columns.Add(new TableColumn { Width = new GridLength(tableWidth * fraction, GridUnitType.Pixel) });
        var group = new TableRowGroup(); table.RowGroups.Add(group);
        void Row(string[] values, bool header = false)
        {
            var row = new TableRow(); group.Rows.Add(row);
            for (int col = 0; col < values.Length; col++) row.Cells.Add(new TableCell(new Paragraph(new Run(values[col])) { Margin = new Thickness(3, 0, 3, 0), TextAlignment = col >= 2 ? (header ? TextAlignment.Center : TextAlignment.Right) : TextAlignment.Left, LineHeight = header ? 16 : 24, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, FontSize = 11, FontWeight = header ? FontWeights.Bold : FontWeights.Normal }) { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(.5), Padding = new Thickness(0), Background = header ? Brushes.WhiteSmoke : Brushes.White });
        }
        Row(new[] { "Date", "Activity / payee / reference", "Deposit", "Disbursement", "Balance" }, true);
        Row(new[] { r.ReceiptDate.ToString("MM/dd/yy", CultureInfo.InvariantCulture), "Original receipt", ReceiptDocumentRenderer.Money(r.Total), "", ReceiptDocumentRenderer.Money(r.Total) });
        if (r.Corrected)
        {
            // Do not represent receipt-stage reversals as actual bank disbursements or ledger balances.
            foreach (var e in r.Correction!.Events)
                Row(new[] { e.EffectiveDate.ToString("MM/dd/yy", CultureInfo.InvariantCulture), $"Receipt correction #{e.CorrectionId} — {e.Kind} ({ReceiptDocumentRenderer.Money(e.Amount)} reversed)", "", "", "" });
        }
        for (int n = 0; n < 9; n++) Row(new[] { " ", " ", " ", " ", " " });
        doc.Blocks.Add(table);
        Line("Activity types: filing fee · service fee · attorney draw · refund · other.", 10);
        Line("Notes: __________________________________________________________________");
        Line("_________________________________________________________________________");
        Line("Entered by: ______________________   Reviewed by: ______________________");
        Line($"NeoLaw · Receipt {r.ReceiptNumber:000000} · Not a bank deposit confirmation", 10);
        return doc;
    }
}
