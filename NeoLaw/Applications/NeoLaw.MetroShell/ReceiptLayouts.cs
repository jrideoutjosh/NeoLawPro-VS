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
            var entry = new StackPanel { Margin = new Thickness(8, 0, 0, 2) }; p.Children.Add(entry);
            var details = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            Pair(entry, i.Method, ReceiptDocumentRenderer.Money(i.Amount), 12, true); entry.Children.Add(details);
            if (r.Corrected && !historical) details.Children.Add(Text(ReceiptDocumentRenderer.InstrumentStatus(r, i.LineNo), 10, true));
            details.Children.Add(Text("Received from: " + i.Payer + (i.ThirdParty ? " (third-party payer)" : ""), 11));
            if (!string.IsNullOrWhiteSpace(i.Reference) && i.Method is ("Check" or "Money Order" or "Cashier's Check")) details.Children.Add(Text("Reference: " + i.Reference, 11));
        }
        Rule(p); p.Children.Add(Text("ALLOCATION OF PAYMENT", 10, true));
        foreach (var a in r.Allocations)
        {
            var entry = new StackPanel { Margin = new Thickness(8, 0, 0, 2) }; p.Children.Add(entry);
            var details = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            Pair(entry, a.Destination + " · " + a.Attorney, ReceiptDocumentRenderer.Money(a.Amount), 12, true); entry.Children.Add(details);
            details.Children.Add(Text(string.IsNullOrWhiteSpace(a.Matter) ? "Client account — no matter" : a.Matter, 11));
            if (!string.IsNullOrWhiteSpace(a.Purpose)) details.Children.Add(Text(a.Purpose, 11));
            if (r.Corrected && !historical) Pair(details, "Remaining allocation credit", ReceiptDocumentRenderer.Money(ReceiptDocumentRenderer.Remaining(r, a.LineNo)), 11);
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
            if (!IndividualTrustActivity.Eligible(r)) throw new InvalidOperationException("Receipt is not eligible for activity sheets.");
            return IndividualTrustActivity.Build(r, b, size, reprint);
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
            // Retain structural indentation from the receipt renderer, including on narrow rolls.
            double indent = p.Margin.Left * (thermal && size.Width < 250 ? 0.75 : 1);
            p.Margin = new Thickness(indent, 1, 0, Math.Min(p.Margin.Bottom, 2));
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
}
