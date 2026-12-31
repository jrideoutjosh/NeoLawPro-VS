using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

internal sealed record GuidedCash(decimal Currency, decimal Coins);

// Orchestration only: no additional deposit preparation endpoint or request key.
internal static class GuidedDepositWizard
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    private static bool Has(string permission) => TickXLogin.Current is { } a && a.Permissions.Contains(permission);
    private static string Money(decimal amount) => amount.ToString("C2", Us);
    private static TextBlock Text(string text, double size = 13, bool bold = false) => new()
    { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black, Margin = new Thickness(0, 0, 0, 7) };
    private static Button Button(string text) => new() { Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 5) };
    private static Window MakeWindow(Window owner, string title, double height) => new()
    { Owner = owner, Title = title, Width = 790, Height = height, MaxWidth = SystemParameters.WorkArea.Width, MaxHeight = SystemParameters.WorkArea.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Brushes.Black };
    private static bool Amount(string text, out decimal value) => decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, Us, out value) && value >= 0 && decimal.Round(value, 2) == value;
    private static TextBox AmountBox(string text = "") => new() { Text = text, Width = 105, MaxLength = 18, Margin = new Thickness(0, 0, 14, 6) };
    private static void Field(Panel panel, string label, TextBox box)
    { var t = Text(label); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 7, 6); panel.Children.Add(t); panel.Children.Add(box); }
    private static string Totals(DepositInstrument[] items) => $"{items.Select(x => x.ReceiptId).Distinct().Count()} receipts · {items.Length} instruments\nCash: {Money(items.Where(x => x.Method == "Cash").Sum(x => x.Amount))}    Checks / equivalents: {Money(items.Where(x => x.Method != "Cash").Sum(x => x.Amount))}\nTOTAL: {Money(items.Sum(x => x.Amount))}";

    // Null means cancelled: caller must not allocate a request key or write anything.
    internal static GuidedCash? VerifyAndReview(Window owner, string fund, DateOnly day, string reference, DepositInstrument[] items)
    {
        var cash = items.Where(x => x.Method == "Cash").Sum(x => x.Amount);
        var checks = items.Where(x => x.Method != "Cash").Sum(x => x.Amount);
        var win = MakeWindow(owner, "TickX · Guided deposit · TEST ONLY", 690);
        var root = new DockPanel { Margin = new Thickness(16) }; win.Content = root;
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var step = Text("1 Select   →   2 Verify   →   3 Review   →   4 Prepare   →   5 Documents / Finish", 12, true); top.Children.Add(step);
        var heading = Text("2 · Physical verification", 20, true); top.Children.Add(heading);
        top.Children.Add(Text($"{fund} · Intended deposit {day:MM/dd/yyyy}"));
        var bottom = new StackPanel(); DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        var status = Text("Compare the actual instruments against the selected receipt lines."); bottom.Children.Add(status);
        var nav = new WrapPanel(); bottom.Children.Add(nav);
        var cancel = Button("Cancel / change selection"); var back = Button("Back"); var next = Button("Next: Review");
        nav.Children.Add(cancel); nav.Children.Add(back); nav.Children.Add(next);
        var body = new StackPanel(); root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var verify = new StackPanel(); body.Children.Add(verify);
        verify.Children.Add(Text(Totals(items), 15, true));
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, ItemsSource = items, MaxHeight = 240, MinHeight = 90, Margin = new Thickness(0, 0, 0, 10) };
        void Col(string title, string property, double width, string? format = null)
        { var binding = new System.Windows.Data.Binding(property); if (format != null) binding.StringFormat = format; var style = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle); GridOverflowToolTip.Apply(style); grid.Columns.Add(new DataGridTextColumn { Header = title, Binding = binding, Width = new DataGridLength(width), ElementStyle = style }); }
        Col("Receipt / line", "ReceiptLabel", 95); Col("Client", "ClientName", 180); Col("Method", "Method", 95); Col("Reference", "Reference", 110); Col("Amount", "Amount", 100, "C2"); verify.Children.Add(grid);
        verify.Children.Add(Text("Enter actual counted amounts (not the expected totals).", 13, true));
        var fields = new WrapPanel(); verify.Children.Add(fields);
        var bills = AmountBox(cash == 0 ? "0.00" : ""); var coins = AmountBox(cash == 0 ? "0.00" : ""); var checkAmount = AmountBox(checks == 0 ? "0.00" : "");
        Field(fields, "Currency ($)", bills); Field(fields, "Coins ($)", coins); Field(fields, "Checks ($)", checkAmount);
        var attested = new CheckBox { Content = "I compared each physical instrument with its receipt line.", Margin = new Thickness(0, 6, 0, 6), Foreground = Brushes.Black }; verify.Children.Add(attested);
        var review = new StackPanel { Visibility = Visibility.Collapsed }; body.Children.Add(review);
        var reviewText = Text("", 15); review.Children.Add(reviewText);
        review.Children.Add(Text("Prepare commits the selected instruments to one immutable group. Cash verification is recorded separately after preparation. Printing and bank reconciliation are not part of that commit.", 13));
        bool reviewing = false; GuidedCash? result = null;
        bool Valid(out decimal b, out decimal c)
        { bool vb = Amount(bills.Text, out b), vc = Amount(coins.Text, out c), vk = Amount(checkAmount.Text, out var k); return vb && vc && vk && b == decimal.Truncate(b) && b <= cash && c <= cash && b + c == cash && k == checks && attested.IsChecked == true; }
        void Update()
        {
            bool ok = Valid(out var b, out var c); next.IsEnabled = ok; back.IsEnabled = reviewing;
            if (!reviewing) status.Text = ok ? "Counted amounts agree; ready to review." : "Enter matching cash and check totals and confirm instrument comparison.";
            else reviewText.Text = $"{fund} · Intended deposit {day:MM/dd/yyyy}\nReference: {(string.IsNullOrWhiteSpace(reference) ? "—" : reference)}\n\n{Totals(items)}\n\nCounted currency: {Money(b)}\nCounted coins: {Money(c)}\nCounted checks: {Money(checks)}";
        }
        bills.TextChanged += (_, _) => Update(); coins.TextChanged += (_, _) => Update(); checkAmount.TextChanged += (_, _) => Update(); attested.Checked += (_, _) => Update(); attested.Unchecked += (_, _) => Update();
        cancel.Click += (_, _) => win.DialogResult = false;
        back.Click += (_, _) => { reviewing = false; verify.Visibility = Visibility.Visible; review.Visibility = Visibility.Collapsed; heading.Text = "2 · Physical verification"; next.Content = "Next: Review"; Update(); };
        next.Click += (_, _) =>
        {
            if (!Valid(out var b, out var c)) return;
            if (!reviewing) { reviewing = true; verify.Visibility = Visibility.Collapsed; review.Visibility = Visibility.Visible; heading.Text = "3 · Review deposit"; next.Content = "Prepare deposit"; status.Text = "Review the amounts before committing the deposit."; Update(); return; }
            result = new GuidedCash(b, c); win.DialogResult = true;
        };
        Update(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(win); return win.ShowDialog() == true ? result : null;
    }

    // Can be opened after commit, recovery, or from history. Never prepares a group.
    internal static void Complete(Window owner, DepositDocument doc, GuidedCash? counted = null)
    {
        doc.Validate(); var win = MakeWindow(owner, $"TickX · {doc.GroupLabel} · Prepared deposit · TEST ONLY", 550);
        var root = new DockPanel { Margin = new Thickness(16) }; win.Content = root;
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        top.Children.Add(Text("4 Prepare ✓   →   5 Verify saved count / Documents   →   6 Finish", 12, true));
        top.Children.Add(Text($"{doc.GroupLabel} · Deposit prepared", 22, true));
        top.Children.Add(Text($"{doc.Fund} · {doc.DepositDate:MM/dd/yyyy} · Prepared by {doc.PreparedBy ?? "—"}\n{Totals(doc.Items)}", 14));
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var message = Text("The deposit is committed. Do not prepare it again. Print the daily binder separately from the Deposits ribbon.", 13, true); footer.Children.Add(message);
        var close = Button("Finish / close"); footer.Children.Add(close);
        var body = new StackPanel(); root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var countStatus = Text("Cash verification not yet checked."); body.Children.Add(countStatus);
        var countFields = new WrapPanel(); body.Children.Add(countFields);
        var bills = AmountBox(counted?.Currency.ToString("0.00", Us) ?? (doc.CashTotal == 0 ? "0.00" : ""));
        var coins = AmountBox(counted?.Coins.ToString("0.00", Us) ?? (doc.CashTotal == 0 ? "0.00" : ""));
        Field(countFields, "Currency ($)", bills); Field(countFields, "Coins ($)", coins);
        var confirm = new CheckBox { Content = "I confirm the actual currency and coin count.", Foreground = Brushes.Black, Margin = new Thickness(0, 0, 0, 6) }; body.Children.Add(confirm);
        var cashActions = new WrapPanel(); body.Children.Add(cashActions); var save = Button("Record verified cash count"); var refresh = Button("Refresh status"); cashActions.Children.Add(save); cashActions.Children.Add(refresh);
        body.Children.Add(Text("Documents", 16, true));
        var docs = new WrapPanel(); body.Children.Add(docs); var itemization = Button("Deposit itemization / recovery…"); var bank = Button("Bank ticket proof…"); var evidence = Button("Bank acknowledgment…");
        foreach (var button in new[] { itemization, bank, evidence }) docs.Children.Add(button);
        var printStatus = Text("No controlled print result recorded in this window. Review issuance history before reprinting."); body.Children.Add(printStatus);
        body.Children.Add(Text("Bank ticket remains a test proof, not valid deposit stock. Bank acknowledgment and reconciliation can be completed later.", 12));
        bool busy = false, countLoaded = false, reviewLoaded = false, hasReturns = false; DepositCashCount? saved = null;
        bool Valid(out decimal b, out decimal c) { bool vb = Amount(bills.Text, out b), vc = Amount(coins.Text, out c); return vb && vc && b == decimal.Truncate(b) && b <= doc.CashTotal && c <= doc.CashTotal && b + c == doc.CashTotal; }
        void Enable()
        {
            bool edit = !busy && countLoaded && reviewLoaded && !hasReturns && saved == null && Has("deposit.cash_verify");
            bills.IsReadOnly = coins.IsReadOnly = !edit; confirm.IsEnabled = edit;
            save.IsEnabled = edit && confirm.IsChecked == true && Valid(out _, out _);
            refresh.IsEnabled = close.IsEnabled = !busy;
            itemization.IsEnabled = !busy && Has("deposit.read");
            bank.IsEnabled = itemization.IsEnabled && reviewLoaded && !hasReturns && countLoaded && saved != null;
            evidence.IsEnabled = !busy && Has("deposit.evidence.read");
        }
        async Task Check()
        {
            countLoaded = reviewLoaded = false; hasReturns = false; saved = null; Enable();
            var correction = await FinancialCorrections.LoadDeposit(doc); DepositItemization.ValidateReview(doc, correction); reviewLoaded = true; hasReturns = correction.Returns.Length > 0;
            if (!Has("deposit.evidence.read")) { countStatus.Text = "Cash count status unavailable: evidence read permission required."; return; }
            var state = await DepositEvidence.Load(doc); saved = state.CashCount; countLoaded = true;
            if (saved != null) { bills.Text = saved.Currency.ToString("0.00", Us); coins.Text = saved.Coins.ToString("0.00", Us); }
            countStatus.Text = (saved is null ? "Cash count not recorded. Confirm and save the actual count." : $"Cash count recorded: {Money(saved.Currency + saved.Coins)} · Verified by {saved.VerifiedBy ?? "—"}") + $" · {state.Documents.Length} bank acknowledgment attachment(s)." + (hasReturns ? " Subsequent return: bank review required; cash verification and ticket proof blocked." : "");
        }
        async Task Run(Func<Task> action)
        { if (busy) return; busy = true; Enable(); try { await action(); } catch (Exception ex) { countLoaded = reviewLoaded = false; countStatus.Text = "Status or operation not confirmed. Refresh before retrying. " + ex.Message; } finally { busy = false; Enable(); } }
        bills.TextChanged += (_, _) => Enable(); coins.TextChanged += (_, _) => Enable(); confirm.Checked += (_, _) => Enable(); confirm.Unchecked += (_, _) => Enable();
        refresh.Click += async (_, _) => await Run(Check); win.Loaded += async (_, _) => await Run(Check);
        save.Click += async (_, _) => await Run(async () =>
        {
            if (!Has("deposit.cash_verify") || !countLoaded || !reviewLoaded || hasReturns || saved != null || confirm.IsChecked != true || !Valid(out var b, out var c)) return;
            if (MessageBox.Show(win, "Permanently record this cash count? Corrections to the saved breakdown are not implemented.", "Confirm cash verification", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await Check(); if (hasReturns || !countLoaded || saved != null) return;
            var result = await DepositEvidence.SaveCount(doc, b, c);
            if (result.CashCount is not { } verified || verified.Currency != b || verified.Coins != c) throw new InvalidOperationException("Cash count not confirmed.");
            await Check();
        });
        void PrintResult(string result) => printStatus.Text = "This session: " + result;
        itemization.Click += async (_, _) => await Run(async () => { DepositItemization.Show(win, doc, false, PrintResult); await Check(); });
        bank.Click += async (_, _) => await Run(async () => { await Check(); if (reviewLoaded && !hasReturns && saved != null) DepositTicketProof.Show(win, doc); await Check(); });
        evidence.Click += async (_, _) => await Run(async () => { DepositEvidence.Show(win, doc); await Check(); });
        close.Click += (_, _) => win.Close(); win.Closing += (_, e) => { if (busy) e.Cancel = true; }; Enable(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(win); win.ShowDialog();
    }
}
