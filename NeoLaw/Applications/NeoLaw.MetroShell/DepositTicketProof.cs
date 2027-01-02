using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Linq;

namespace NeoLaw.MetroShell;

// Test-only form proof. No bank encoding, account numbers or financial writes.
internal static class DepositTicketProof
{
    private const double W = 324, H = 852, Left = 52, Right = 300, Top = 24, Bottom = 832;
    private const int MaxChecks = 27;
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    private static string Money(decimal n) => n.ToString("C2", Us);
    // A display-name hint, not a verified legal surname. Keep receipt/line identity authoritative.
    private static string ClientHint(string name)
    {
        var words = (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "—";
        var normalized = string.Join(" ", words);
        string Key(string word) => word.TrimEnd('.', ',').ToUpperInvariant();
        if (words.Any(w => Key(w) is "LLC" or "LLP" or "INC" or "CORP" or "LTD" or "TRUST" or "ESTATE" or "COMPANY" or "FOUNDATION" or "ASSOCIATION" or "BANK")) return normalized;
        int comma = normalized.IndexOf(',');
        if (comma > 0) return normalized[..comma].Trim();
        int last = words.Length - 1;
        while (last > 0 && Key(words[last]) is "JR" or "SR" or "II" or "III" or "IV" or "V") last--;
        return words[last];
    }
    private static bool TryCash(string text, out decimal amount) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, Us, out amount) && amount >= 0 && decimal.Round(amount, 2) == amount;
    private static TextBlock Label(string text, double size = 12, bool bold = false) => new()
    { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap };
    internal static void Show(Window owner, DepositDocument doc, bool simple = false, Action<string>? printResult = null)
    {
        doc.Validate();
        var branding = ReceiptDocumentRenderer.ReadBranding();
        var window = new Window { Owner = owner, Title = doc.GroupLabel + " · Bank ticket proof · NOT FOR DEPOSIT", Width = 700, Height = 850, MaxWidth = SystemParameters.WorkArea.Width, MaxHeight = SystemParameters.WorkArea.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Brushes.Black };
        var root = new DockPanel { Margin = new Thickness(10) };
        var controls = new StackPanel(); DockPanel.SetDock(controls, Dock.Top); root.Children.Add(controls);
        controls.Children.Add(Label("TEST PROOF ONLY — NOT FOR DEPOSIT. No account or MICR encoding.", 14, true));
        controls.Children.Add(Label($"{doc.GroupLabel} | {doc.Fund} | {doc.DepositDate:MM/dd/yyyy} | {doc.InstrumentCount} instruments"));
        controls.Children.Add(Label("Expected cash: " + Money(doc.CashTotal) + "   |   Checks / equivalents: " + Money(doc.CheckTotal) + "   |   Total: " + Money(doc.Total)));
        var fields = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
        var bills = new TextBox { Width = 85, MaxLength = 18, Text = doc.CashTotal == 0 ? "0.00" : "" };
        var coins = new TextBox { Width = 85, MaxLength = 18, Text = doc.CashTotal == 0 ? "0.00" : "" };
        void Field(string name, TextBox box) { fields.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }); box.Margin = new Thickness(0, 0, 14, 0); fields.Children.Add(box); }
        Field("Currency ($)", bills); Field("Coins ($)", coins); controls.Children.Add(fields);
        var status = Label("Enter the counted currency and coins. Save the verified count before printing."); controls.Children.Add(status);
        var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) }; controls.Children.Add(buttons);
        Button Btn(string s) { var b = new Button { Content = s, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4) }; buttons.Children.Add(b); return b; }
        var verify = Btn("Save cash count"); var reload = Btn("Reload saved count"); var print = Btn("Print custom stock…"); var letter = Btn("Print letter calibration…"); var overflow = Btn("Print attached list…"); var close = Btn("Close");
        if (simple) { fields.Visibility = Visibility.Collapsed; verify.Visibility = Visibility.Collapsed; letter.Visibility = Visibility.Collapsed; reload.Content = "Retry loading count"; print.Content = "Print deposit slip (proof)…"; }
        var viewer = new DocumentViewer { Zoom = 85 }; root.Children.Add(viewer); window.Content = root;
        // Never allow the viewer's toolbar or Ctrl+P to bypass cash/media checks.
        CommandManager.AddPreviewCanExecuteHandler(window, (_, e) =>
        { if (e.Command == ApplicationCommands.Print) { e.CanExecute = false; e.Handled = true; } });
        CommandManager.AddPreviewExecutedHandler(window, (_, e) =>
        { if (e.Command == ApplicationCommands.Print) e.Handled = true; });
        decimal currency = 0, coin = 0;
        bool customSubmitted = false, attachmentSubmitted = false;
        bool loaded = false, busy = false; string? returnWarning = null; DepositCashCount? saved = null;
        window.Closing += (_, e) => { if (busy) e.Cancel = true; };
        bool Verified() => TryCash(bills.Text, out currency) && TryCash(coins.Text, out coin)
            && currency == decimal.Truncate(currency) && currency <= doc.CashTotal && coin <= doc.CashTotal
            && currency + coin == doc.CashTotal;
        void Refresh()
        {
            print.IsEnabled = letter.IsEnabled = overflow.IsEnabled = false;
            bills.IsReadOnly = coins.IsReadOnly = !loaded || busy || saved != null;
            reload.Visibility = !simple || (!loaded && !busy) ? Visibility.Visible : Visibility.Collapsed; reload.IsEnabled = !busy; close.IsEnabled = !busy; verify.IsEnabled = false;
            bool verified = Verified();
            try
            {
                viewer.Document = Build(doc, branding, verified ? currency : null, verified ? coin : null, false);
                bool confirmed = returnWarning == null && loaded && !busy && verified && saved != null && saved.Currency == currency && saved.Coins == coin;
                verify.IsEnabled = returnWarning == null && loaded && !busy && verified && saved == null;
                print.IsEnabled = letter.IsEnabled = confirmed;
                overflow.IsEnabled = confirmed && doc.Items.Count(x => x.Method != "Cash") > MaxChecks; if (simple) overflow.Visibility = doc.Items.Count(x => x.Method != "Cash") > MaxChecks ? Visibility.Visible : Visibility.Collapsed;
                status.Text = returnWarning ?? (!loaded ? "Load saved cash count before printing." : saved != null ? "Cash count saved. Proof only; use actual-size printing." : verified ? "Cash count agrees. Save cash count to enable printing." : "Enter counted currency and coins. Printing remains disabled until saved.");
            }
            catch (Exception ex) { viewer.Document = null; status.Text = "Proof unavailable: " + ex.Message; }
        }
        async System.Threading.Tasks.Task Print(bool calibration, bool attachment = false)
        {
            if (busy || returnWarning != null || !loaded || saved == null || !Verified() || saved.Currency != currency || saved.Coins != coin) return;
            busy = true; Refresh(); string? result = null;
            try
            {
                // Rebuild from the immutable group and current verified cash count.
                if (!loaded || saved == null || !Verified() || saved.Currency != currency || saved.Coins != coin) return;
                var fixedDoc = attachment ? BuildAttachment(doc) : Build(doc, branding, currency, coin, calibration);
                var dialog = new PrintDialog(); if (dialog.ShowDialog() != true) { result = "Printing cancelled; deposit unchanged."; return; }
                var queue = dialog.PrintQueue; queue.Refresh();
                double pw = calibration ? 816 : W, ph = calibration ? 1056 : H;
                double ox = calibration ? (pw - W) / 2 : 0, oy = calibration ? (ph - H) / 2 : 0;
                // The letter proof includes an exact-size outline; custom stock has a 1/4 inch safe margin.
                double minX = attachment ? 48 : calibration ? ox : 24, minY = attachment ? 48 : calibration ? oy : Top, maxX = attachment ? 768 : calibration ? ox + W : Right, maxY = attachment ? 1008 : calibration ? oy + H : Bottom;
                bool Matches(PrintTicket? t, string source)
                {
                    if (t == null) return false;
                    try
                    {
                        var (w, h) = Media(t); var caps = queue.GetPrintCapabilities(t); var a = caps.PageImageableArea;
                        bool Near(double? n, double target) => n.HasValue && double.IsFinite(n.Value) && Math.Abs(n.Value - target) <= 2;
                        System.Diagnostics.Debug.WriteLine($"NeoLaw deposit proof: {queue.FullName}; {source}; ticket {w:0.0} x {h:0.0} DIP; caps {caps.OrientedPageMediaWidth:0.0} x {caps.OrientedPageMediaHeight:0.0} DIP");
                        return Near(w ?? caps.OrientedPageMediaWidth, pw) && Near(h ?? caps.OrientedPageMediaHeight, ph)
                          && (!caps.OrientedPageMediaWidth.HasValue || Near(caps.OrientedPageMediaWidth, pw)) && (!caps.OrientedPageMediaHeight.HasValue || Near(caps.OrientedPageMediaHeight, ph))
                          && t.PageOrientation is not (PageOrientation.Landscape or PageOrientation.ReverseLandscape or PageOrientation.ReversePortrait)
                          && t.Duplexing is not (Duplexing.TwoSidedLongEdge or Duplexing.TwoSidedShortEdge)
                          && (t.CopyCount ?? 1) == 1 && (t.PageScalingFactor ?? 100) == 100 && a != null
                          && a.OriginWidth <= minX && a.OriginHeight <= minY && a.OriginWidth + a.ExtentWidth >= maxX && a.OriginHeight + a.ExtentHeight >= maxY;
                    }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine("NeoLaw deposit proof ticket: " + ex.GetType().Name); return false; }
                }
                PrintTicket? chosen = dialog.PrintTicket;
                if (!Matches(chosen, "dialog"))
                {
                    chosen = queue.UserPrintTicket;
                    if (!Matches(chosen, "user defaults")) { chosen = queue.DefaultPrintTicket; if (!Matches(chosen, "printer defaults")) throw new InvalidOperationException(calibration ? "Select portrait US Letter, single-sided, one copy, actual size." : "Select custom portrait 3.375 × 8.875 inch stock, single-sided, one copy, actual size, manual feed."); }
                    if (MessageBox.Show(window, "The dialog ticket is incompatible. Use the selected printer's compatible defaults instead? Verify the paper source and actual-size scaling.", "Confirm printer defaults", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                }
                if (!calibration && MessageBox.Show(window, "Confirm blank 3⅜ × 8⅞ inch stock is loaded in the selected printer's manual feed slot. This is a proof only, not a bank deposit ticket.", "Confirm stock", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                if (!attachment && doc.Items.Count(x => x.Method != "Cash") > MaxChecks && MessageBox.Show(window, "This ticket includes an attached-list subtotal. Print the separate attached list as well. Continue?", "Overflow list required", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
                var review = await FinancialCorrections.LoadDeposit(doc); if (review.Returns.Length > 0) { returnWarning = review.Warning + " Printing blocked."; result = returnWarning; loaded = false; return; }
                dialog.PrintTicket = chosen!; dialog.PrintDocument(fixedDoc.DocumentPaginator, $"NeoLaw TEST {doc.GroupLabel} deposit ticket proof"); result = "Proof print job submitted; saved cash count and deposit unchanged.";
                if (!calibration && !attachment) customSubmitted = true;
                if (attachment) attachmentSubmitted = true;
                if (customSubmitted) printResult?.Invoke(doc.Items.Count(x => x.Method != "Cash") > MaxChecks && !attachmentSubmitted ? "Deposit slip submitted; print the required attached list too." : "Deposit slip proof submitted. Verify the printed output; continue to binder when ready.");
            }
            catch (Exception ex) { result = "Print not completed: " + ex.Message; }
            finally { busy = false; Refresh(); if (result != null) status.Text = result; }
        }
        async System.Threading.Tasks.Task LoadOrSave(bool write)
        {
            if (busy) return;
            if (write && (!loaded || saved != null || !Verified())) return;
            if (write && MessageBox.Show(window, "Permanently record this currency and coin breakdown? Corrections are not implemented yet.", "Confirm cash count", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            busy = true; Refresh();
            try
            {
                var review = await FinancialCorrections.LoadDeposit(doc);
                if (review.Returns.Length > 0) { returnWarning = review.Warning + " Printing blocked."; loaded = false; busy = false; Refresh(); return; }
                returnWarning = null;
                var state = write ? await DepositEvidence.SaveCount(doc, currency, coin) : await DepositEvidence.Load(doc);
                saved = state.CashCount; loaded = true;
                if (saved != null) { bills.Text = saved.Currency.ToString("0.00", Us); coins.Text = saved.Coins.ToString("0.00", Us); }
                busy = false; Refresh();
            }
            catch (Exception ex) { loaded = false; busy = false; Refresh(); status.Text = "Cash count operation not confirmed. Reload before retrying. " + ex.GetType().Name; }
        }
        verify.Click += async (_, _) => await LoadOrSave(true); reload.Click += async (_, _) => await LoadOrSave(false); window.Loaded += async (_, _) => await LoadOrSave(false);
        bills.TextChanged += (_, _) => Refresh(); coins.TextChanged += (_, _) => Refresh(); print.Click += async (_, _) => await Print(false); letter.Click += async (_, _) => await Print(true); overflow.Click += async (_, _) => await Print(true, true); close.Click += (_, _) => window.Close();
        Refresh(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(window); window.ShowDialog();
    }
    private static (double? Width, double? Height) Media(PrintTicket ticket)
    {
        using var stream = ticket.GetXmlStream(); var xml = XDocument.Load(stream); XNamespace f = "http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework";
        bool Named(XElement e, string n) => ((string?)e.Attribute("name"))?.Split(':').Last() == n;
        var option = xml.Descendants(f + "Feature").FirstOrDefault(e => Named(e, "PageMediaSize"))?.Element(f + "Option");
        double? Read(string n) => double.TryParse(option?.Elements(f + "ScoredProperty").FirstOrDefault(e => Named(e, n))?.Element(f + "Value")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v * 96 / 25400 : null;
        return (Read("MediaSizeWidth") ?? ticket.PageMediaSize?.Width, Read("MediaSizeHeight") ?? ticket.PageMediaSize?.Height);
    }
    internal static FixedDocument Build(DepositDocument doc, ReceiptBranding branding, decimal? currency, decimal? coins, bool calibration)
    {
        doc.Validate();
        bool verified = currency.HasValue && coins.HasValue;
        if (currency.HasValue != coins.HasValue || (verified && (currency!.Value < 0 || coins!.Value < 0 || currency.Value != decimal.Truncate(currency.Value) || decimal.Round(coins.Value, 2) != coins.Value || currency.Value > doc.CashTotal || coins.Value > doc.CashTotal || currency.Value + coins.Value != doc.CashTotal))) throw new InvalidDataException("Cash count mismatch.");
        var checks = doc.Items.Where(x => x.Method != "Cash").ToArray();
        double pw = calibration ? 816 : W, ph = calibration ? 1056 : H, ox = (pw - W) / 2, oy = (ph - H) / 2;
        var page = new FixedPage { Width = pw, Height = ph, Background = Brushes.White };
        void Place(UIElement e, double x, double y) { FixedPage.SetLeft(e, ox + x); FixedPage.SetTop(e, oy + y); page.Children.Add(e); }
        void Text(string s, double x, double y, double width, double height, double size = 10, bool bold = false, TextAlignment align = TextAlignment.Left)
        {
            var t = new TextBlock { Text = s, FontFamily = new FontFamily("Arial"), FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = Brushes.Black, Width = width, TextAlignment = align, TextWrapping = TextWrapping.Wrap };
            t.Measure(new Size(width, double.PositiveInfinity)); if (t.DesiredSize.Height > height + 0.1) throw new InvalidDataException("Text does not fit ticket proof: " + (bold ? "heading" : "field") + ". No content was truncated."); Place(t, x, y);
        }
        void Line(double x1, double y1, double x2, double y2, double thickness = .65)
        { var l = new Line { X1 = 0, Y1 = 0, X2 = x2 - x1, Y2 = y2 - y1, Stroke = Brushes.Black, StrokeThickness = thickness }; Place(l, x1, y1); }
        if (calibration) { var outline = new Rectangle { Width = W, Height = H, Stroke = Brushes.Gray, StrokeThickness = .5, StrokeDashArray = new DoubleCollection { 4, 3 } }; Place(outline, 0, 0); }
        Text("TEST PROOF — NOT FOR DEPOSIT", Left, 24, Right - Left, 16, 10, true, TextAlignment.Center);
        Text("DEPOSIT TICKET", Left, 42, Right - Left, 20, 14, true, TextAlignment.Center);
        Text("First Missouri State Bank", Left, 64, Right - Left, 15, 11);
        Text("Poplar Bluff, MO 63901", Left, 80, Right - Left, 15, 10);
        Text(branding.FirmName, Left, 109, Right - Left, 28, 12, true);
        Text(doc.Fund == "Trust" ? "MISSOURI LAWYERS TRUST ACCOUNT" : "OPERATING ACCOUNT", Left, 139, Right - Left, 15, 10, true);
        Text((branding.Address ?? "").Replace("/n", "\n"), Left, 155, Right - Left, 33, 10);
        Text($"DATE {doc.DepositDate:MM/dd/yyyy} | {doc.GroupLabel}", Left, 190, Right - Left, 15, 10, true);
        Text("Checks and other items received for deposit subject to the provisions of the Uniform Commercial Code or any applicable collection agreement. Deposits may not be available for immediate withdrawal.", Left + 2, 208, Right - Left - 4, 43, 7.5);
        Text(verified ? "CASH VERIFIED — PROOF ONLY" : $"CASH UNVERIFIED — EXPECTED {Money(doc.CashTotal)}", Left, 252, Right - Left, 12, 8, true);
        const double xDollar = 211, xCent = 271, y0 = 266, rowH = 15.5, step = 100;
        const int rows = 33; double end = y0 + rowH * rows;
        const int stepRow = 21; // Check 18 begins at row 21.
        double RowLeft(int row) => row >= stepRow ? step : Left;
        for (int i = 0; i <= rows; i++)
        {
            double x = i <= stepRow ? Left : step;
            double y = y0 + i * rowH;
            if (i >= 5 && i <= 30 && i % 2 == 0)
            {
                var dash = new Line { X1 = 0, Y1 = 0, X2 = xDollar - x, Y2 = 0, Stroke = Brushes.Black, StrokeThickness = .55, StrokeDashArray = new DoubleCollection { 3, 3 } }; Place(dash, x, y);
                Line(xDollar, y, Right, y, .55);
            }
            else Line(x, y, Right, y, i == rows ? 1.2 : .55);
        }
        Line(Left, y0, Left, y0 + stepRow * rowH); Line(step, y0 + stepRow * rowH, step, end);
        foreach (var x in new[] { xDollar, xCent, Right }) Line(x, y0, x, end);
        void Cell(int row, string desc, decimal? amount = null, bool bold = false, string? clientHint = null)
        {
            double x = RowLeft(row), y = y0 + row * rowH + 1;
            if (clientHint is null) Text(desc, x + 3, y, xDollar - x - 6, rowH - 2, 8.5, bold);
            else
            {
                // Reserve the entire receipt/line prefix; only the name hint may be shortened.
                double available = xDollar - x - 6;
                var prefix = new TextBlock { Text = desc, FontFamily = new FontFamily("Arial"), FontSize = 8.5, TextWrapping = TextWrapping.NoWrap, Foreground = Brushes.Black };
                prefix.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double prefixWidth = Math.Ceiling(prefix.DesiredSize.Width) + 3;
                if (prefixWidth >= available || prefix.DesiredSize.Height > rowH - 2) throw new InvalidDataException("Receipt identifier does not fit the ticket.");
                Place(prefix, x + 3, y);
                var hint = new TextBlock { Text = clientHint, FontFamily = new FontFamily("Arial"), FontSize = 8.5, Width = available - prefixWidth, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.Black };
                hint.Measure(new Size(hint.Width, double.PositiveInfinity));
                if (hint.DesiredSize.Height > rowH - 2) throw new InvalidDataException("Client identifier does not fit ticket row height.");
                Place(hint, x + 3 + prefixWidth, y);
            }
            if (amount.HasValue)
            {
                var n = amount.Value; var d = decimal.Truncate(n); var cents = (n - d) * 100;
                Text(d.ToString("N0", Us), xDollar + 2, y, xCent - xDollar - 4, rowH - 2, 8.5, bold, TextAlignment.Right);
                Text(cents.ToString("00", Us), xCent + 2, y, Right - xCent - 4, rowH - 2, 8.5, bold, TextAlignment.Right);
            }
        }
        Text("ITEM", Left + 3, y0 + 1, xDollar - Left - 6, 13, 8, true); Text("DOLLARS", xDollar + 2, y0 + 1, xCent - xDollar - 4, 13, 8, true, TextAlignment.Right); Text("CENTS", xCent + 2, y0 + 1, Right - xCent - 4, 13, 7, true, TextAlignment.Right);
        Cell(1, "CURRENCY", currency); Cell(2, "COINS", coins); Cell(3, "CHECKS — LIST EACH SEPARATELY", null, true);
        for (int i = 0; i < MaxChecks; i++)
        {
            var description = i < checks.Length ? $"{i + 1}. {checks[i].ReceiptNumber:000000}/{checks[i].LineNo}" : $"{i + 1}.";
            Cell(i + 4, description, i < checks.Length ? checks[i].Amount : null, clientHint: i < checks.Length ? ClientHint(checks[i].ClientName) : null);
        }
        Cell(31, "ATTACHED LIST", checks.Length > MaxChecks ? checks.Skip(MaxChecks).Sum(x => x.Amount) : null, true);
        Cell(32, "TOTAL DEPOSIT", doc.Total, true);
        Text("PLEASE BE SURE ALL ITEMS ARE PROPERLY ENDORSED.", step, end + 4, Right - step, 20, 7.5, true, TextAlignment.Center);
        Text("PROOF ONLY — NO BANK ENCODING", Left, 805, Right - Left, 13, 8, true, TextAlignment.Center);
        Text("Do not submit to bank.", Left, 818, Right - Left, 12, 8, true, TextAlignment.Center);
        // Leave the entire left-side encoding strip blank on the custom stock.
        var fixedDoc = new FixedDocument(); fixedDoc.DocumentPaginator.PageSize = new Size(pw, ph); var content = new PageContent(); ((IAddChild)content).AddChild(page); fixedDoc.Pages.Add(content); return fixedDoc;
    }
    private static FixedDocument BuildAttachment(DepositDocument doc)
    {
        doc.Validate();
        var items = doc.Items.Where(x => x.Method != "Cash").Skip(MaxChecks).ToArray();
        if (items.Length == 0) throw new InvalidDataException("No overflow instruments.");
        var result = new FixedDocument(); result.DocumentPaginator.PageSize = new Size(816, 1056);
        const int pageSize = 30; int pages = (items.Length + pageSize - 1) / pageSize;
        for (int p = 0; p < pages; p++)
        {
            var page = new FixedPage { Width = 816, Height = 1056, Background = Brushes.White };
            void Put(string text, double x, double y, double width, bool bold = false, TextAlignment align = TextAlignment.Left)
            {
                var t = new TextBlock { Text = text, Width = width, FontFamily = new FontFamily("Arial"), FontSize = 13, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = Brushes.Black, TextAlignment = align, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
                FixedPage.SetLeft(t, x); FixedPage.SetTop(t, y); page.Children.Add(t);
            }
            Put("TEST PROOF — NOT FOR DEPOSIT · ADDITIONAL CHECK LIST", 48, 48, 720, true, TextAlignment.Center);
            Put($"{doc.GroupLabel} | {doc.Fund} | {doc.DepositDate:MM/dd/yyyy} | Page {p + 1} of {pages}", 48, 82, 720, true);
            Put("Item / Receipt / instrument / client hint", 48, 120, 500, true); Put("Amount", 570, 120, 198, true, TextAlignment.Right);
            var batch = items.Skip(p * pageSize).Take(pageSize).ToArray();
            for (int i = 0; i < batch.Length; i++)
            {
                var item = batch[i]; double y = 150 + i * 24;
                Put($"{MaxChecks + p * pageSize + i + 1}.  {item.ReceiptLabel}  |  {item.Method}  |  {ClientHint(item.ClientName)}", 48, y, 500);
                Put(Money(item.Amount), 570, y, 198, false, TextAlignment.Right);
            }
            Put("Page subtotal", 48, 900, 400, true); Put(Money(batch.Sum(x => x.Amount)), 570, 900, 198, true, TextAlignment.Right);
            Put("Total attached list (all pages)", 48, 936, 460, true); Put(Money(items.Sum(x => x.Amount)), 570, 936, 198, true, TextAlignment.Right);
            Put("Proof only. This subtotal is included in the ticket total, not an additional deposit.", 48, 974, 720);
            var content = new PageContent(); ((IAddChild)content).AddChild(page); result.Pages.Add(content);
        }
        return result;
    }
}
