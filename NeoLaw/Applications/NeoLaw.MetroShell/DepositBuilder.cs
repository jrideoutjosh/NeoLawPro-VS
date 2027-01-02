using System;
using System.Collections.Generic;
using System.ComponentModel;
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
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

public partial class MainWindow
{
    private void OpenDepositBuilder_Click(object sender, RoutedEventArgs e)
    {
        if (_postingBusy || _pendingPosting is not null || _draftTransition) return;
        if (!RequireConnector("Deposit Builder")) return;
        try
        {
            var window = new DepositBuilderWindow(TickXLogin.DraftScope) { Owner = this };
            NeoLaw.SharedUI.NeoLawWindowTheme.Attach(window);
            if (window.ShowDialog() == true) StatusText.Text = "Binder submitted to printer · verify printed pages.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Deposit builder: " + ex.GetType().Name);
            MessageBox.Show(this, "Deposit Builder unavailable. Any pending deposit recovery record has been retained.", "Deposit Builder", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

internal sealed record DepositInstrument(long ReceiptId, int LineNo, long ReceiptNumber, DateOnly ReceiptDate,
    string ClientName, string Method, decimal Amount, string Reference, string Payer, bool ThirdParty, string Attorneys, string? Fund = null, string? PostedBy = null)
{
    public string PostedByLabel => PostedBy ?? "—";
    public string ReceiptLabel => $"{ReceiptNumber:000000} / {LineNo}";
    public string DateLabel => ReceiptDate.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
}
internal sealed record DepositPage<T>(bool TestOnly, T[] Items);
internal sealed record DepositHistory(long GroupId, DateOnly DepositDate, string Fund, string Reference, int InstrumentCount, decimal Total, string? PreparedBy = null, string? VerifiedBy = null)
{
    public string PreparedByLabel => PreparedBy ?? "—";
    public string VerifiedByLabel => VerifiedBy ?? "—";
    public string GroupLabel => $"{(Fund == "Trust" ? "TD" : "OD")}-{GroupId:000000}";
    public string DateLabel => DepositDate.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
}
internal sealed record DepositKey(long ReceiptId, int LineNo);
internal sealed record DepositRequest(Guid RequestKey, string Fund, DateOnly DepositDate, string Reference, string WorkstationUser, DepositKey[] Selection, GuidedCash? VerifiedCash = null);
internal sealed record DepositReply(long GroupId, Guid RequestKey, string Status, bool TestOnly);
internal sealed record DepositDocument(long GroupId, Guid RequestKey, string Fund, DateOnly DepositDate, DateTimeOffset PreparedAt,
    string Reference, string WorkstationUser, string Status, bool TestOnly, int InstrumentCount, int ReceiptCount,
    decimal CashTotal, decimal CheckTotal, decimal Total, DepositInstrument[] Items, string? PreparedBy = null, string? VerifiedBy = null)
{
    public string GroupLabel => $"{(Fund == "Trust" ? "TD" : "OD")}-{GroupId:000000}";
    internal void Validate()
    {
        if (!TestOnly || Status != "prepared" || GroupId <= 0 || RequestKey == Guid.Empty || Fund is not ("Trust" or "Operating") ||
            Items is null || Items.Length != InstrumentCount || Items.Length is < 1 or > 200 ||
            Items.Any(x => x.ReceiptId <= 0 || x.LineNo <= 0 || x.Amount <= 0 || x.ReceiptDate > DepositDate || x.Method is not ("Cash" or "Check" or "Money Order" or "Cashier's Check")) ||
            Items.Select(x => (x.ReceiptId, x.LineNo)).Distinct().Count() != Items.Length || Items.Select(x => x.ReceiptId).Distinct().Count() != ReceiptCount ||
            Items.Where(x => x.Method == "Cash").Sum(x => x.Amount) != CashTotal || Items.Where(x => x.Method != "Cash").Sum(x => x.Amount) != CheckTotal || CashTotal + CheckTotal != Total)
            throw new InvalidDataException("Invalid deposit document.");
    }
    internal void Match(DepositRequest request)
    {
        Validate();
        if (RequestKey != request.RequestKey || Fund != request.Fund || DepositDate != request.DepositDate || Reference != request.Reference || WorkstationUser != request.WorkstationUser ||
            !Items.Select(x => (x.ReceiptId, x.LineNo)).OrderBy(x => x.ReceiptId).ThenBy(x => x.LineNo).SequenceEqual(request.Selection.Select(x => (x.ReceiptId, x.LineNo)).OrderBy(x => x.ReceiptId).ThenBy(x => x.LineNo)))
            throw new InvalidDataException("Deposit recovery identity mismatch.");
    }
}

internal sealed class DepositBuilderWindow : Window
{
    private static readonly HttpClient Http = new(TickXLogin.CreateProtectedHandler()) { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(45) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string LegacyRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeoLaw", "MetroShell", "TestDeposits");
    private string Root => Path.Combine(LegacyRoot, _owner.Replace(':', '-'));
    private string PendingFile => Path.Combine(Root, "pending.json");
    private readonly string _owner;
    private FileStream? _lease;
    private DepositRequest? _pending;
    private readonly Button _resume = Btn("Open deposit…");
    private readonly StackPanel _verifyPanel = new(), _printPanel = new();
    private readonly DataGrid _verifyGrid = MakeGrid(DataGridSelectionMode.Single);
    private DepositInstrument[] _verifySelection = [];
    private readonly TextBlock _verifyStatus = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 8) };
    private readonly TextBlock _stage = new() { FontSize = 17, FontWeight = FontWeights.SemiBold }, _verifySummary = new() { TextWrapping = TextWrapping.Wrap }, _printSummary = new() { FontSize = 17, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _bills = new() { Width = 110, MaxLength = 18 }, _coins = new() { Width = 110, MaxLength = 18 }, _checks = new() { Width = 110, MaxLength = 18 };
    private readonly CheckBox _attested = new() { Content = "I compared the physical instruments with the selected receipt lines.", Margin = new Thickness(0, 12, 0, 12) };
    private readonly Button _back = Btn("Back"), _commit = Btn("Prepare deposit"), _printSlip = Btn("Print deposit slip (test proof)…"), _finish = Btn("Finish"), _binder = Btn("Continue to Binder…"), _ack = Btn("Bank acknowledgment…");
    private TabControl _tabs = null!;
    private TabItem _prepareTab = null!, _historyTab = null!;
    private UIElement _selectPanel = null!, _verifyHost = null!;
    private int _step;
    private DepositDocument? _prepared;
    private bool _depositConfirmed;
    private bool _countConfirmed;
    private static bool Has(string permission) => TickXLogin.Current is { } a && a.Permissions.Contains(permission);
    private bool CanVerify => TickXLogin.DraftScope == _owner && Has("deposit.prepare") && Has("deposit.cash_verify") && Has("deposit.evidence.read") && Has("deposit.read");
    private bool _busy, _loaded, _recoveryFault;
    private readonly ComboBox _fund = new() { Width = 125, ItemsSource = new[] { "Trust", "Operating" }, SelectedIndex = 0 };
    private readonly DatePicker _date = new();
    private readonly TextBox _reference = new() { Width = 220, MaxLength = 200 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
    private readonly TextBlock _totals = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly DataGrid _available = MakeGrid(DataGridSelectionMode.Extended), _history = MakeGrid(DataGridSelectionMode.Single);
    private readonly Button _refresh = Btn("Refresh"), _next = Btn("Next 200"), _all = Btn("Select page"), _clear = Btn("Clear selection"), _finalize = Btn("Next: Verify"), _recover = Btn("Resume pending deposit"), _historyRefresh = Btn("History refresh"), _older = Btn("Older 100"), _preview = Btn("Preview / reprint");
    private DepositInstrument[] _rows = [];
    private DepositHistory[] _historyRows = [];
    private static Button Btn(string text) => new() { Content = text, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4) };
    private static DataGrid MakeGrid(DataGridSelectionMode mode) => new()
    {
        AutoGenerateColumns = false,
        IsReadOnly = true,
        SelectionMode = mode,
        SelectionUnit = DataGridSelectionUnit.FullRow,
        CanUserAddRows = false,
        CanUserDeleteRows = false,
        CanUserResizeColumns = true,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        Background = Brushes.White,
        Foreground = Brushes.Black
    };
    private static void Col(DataGrid grid, string title, string property, double width,
        string? format = null, bool flexible = false, double minWidth = 55)
    {
        var binding = new Binding(property);
        if (format != null) binding.StringFormat = format;
        var style = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);
        GridOverflowToolTip.Apply(style);
        if (format == "C2")
            style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = title,
            Binding = binding,
            ElementStyle = style,
            Width = new DataGridLength(width, flexible ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Pixel),
            MinWidth = minWidth,
            CanUserResize = true
        });
    }
    public DepositBuilderWindow(string owner)
    {
        _owner = owner; Title = "TickX · Prepare Deposit · TEST ONLY"; Width = 1050; Height = 690; MaxWidth = SystemParameters.WorkArea.Width; MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(22, 35, 53)); Foreground = Brushes.White;
        _date.SelectedDate = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Central Standard Time").Date;
        var root = new DockPanel { Margin = new Thickness(14) };
        var header = new StackPanel(); header.Children.Add(new TextBlock { Text = "1 Select  →  2 Verify  →  3 Print", FontSize = 12, Margin = new Thickness(0, 0, 0, 4) }); header.Children.Add(_stage); header.Children.Add(_status); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var tabs = _tabs = new TabControl(); root.Children.Add(tabs); Content = root;
        var builder = new DockPanel { Margin = new Thickness(8) }; var controls = new StackPanel();
        var fields = new WrapPanel();
        void Field(string label, FrameworkElement element) { fields.Children.Add(new TextBlock { Text = label, Foreground = Brushes.Black, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 4) }); element.Margin = new Thickness(0, 0, 12, 4); fields.Children.Add(element); }
        Field("Fund", _fund); Field("Deposit date", _date); Field("Optional reference", _reference); controls.Children.Add(fields);
        var buttons = new WrapPanel(); foreach (var b in new[] { _refresh, _next, _all, _clear, _finalize, _recover }) buttons.Children.Add(b); controls.Children.Add(buttons);
        controls.Children.Add(new TextBlock { Text = "Select physical funds going to the bank. Card payments go straight to the binder. Each deposit can contain up to 200 instruments.", Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap });
        _totals.Foreground = Brushes.DarkGreen; controls.Children.Add(_totals); DockPanel.SetDock(controls, Dock.Top); builder.Children.Add(controls);
        Col(_available, "Receipt / line", "ReceiptLabel", 90, minWidth: 85);
        Col(_available, "Received", "DateLabel", 85, minWidth: 82);
        Col(_available, "Client", "ClientName", 1.35, flexible: true, minWidth: 90);
        Col(_available, "Attorney", "Attorneys", 65, minWidth: 60);
        Col(_available, "Posted by", "PostedByLabel", 1.05, flexible: true, minWidth: 80);
        Col(_available, "Method", "Method", 90, minWidth: 75);
        Col(_available, "Payer", "Payer", 1.2, flexible: true, minWidth: 85);
        Col(_available, "Reference", "Reference", 0.85, flexible: true, minWidth: 75);
        Col(_available, "Amount", "Amount", 110, "C2", minWidth: 100);
        builder.Children.Add(_available);
        _selectPanel = builder;
        var stages = new Grid(); stages.Children.Add(builder);
        _verifyPanel.Margin = _printPanel.Margin = new Thickness(16);
        _verifyPanel.Children.Add(_verifySummary);
        _verifyGrid.MaxHeight = 240; _verifyGrid.MinHeight = 80; _verifyGrid.Margin = new Thickness(0, 8, 0, 0);
        Col(_verifyGrid, "Receipt / line", "ReceiptLabel", 100); Col(_verifyGrid, "Client", "ClientName", 1, flexible: true, minWidth: 120);
        Col(_verifyGrid, "Method", "Method", 100); Col(_verifyGrid, "Reference", "Reference", 1, flexible: true, minWidth: 100); Col(_verifyGrid, "Amount", "Amount", 110, "C2");
        _verifyPanel.Children.Add(_verifyGrid);
        var amounts = new WrapPanel { Margin = new Thickness(0, 15, 0, 0) };
        void CountField(string label, TextBox input)
        {
            var field = new StackPanel { Margin = new Thickness(0, 0, 15, 0) };
            field.Children.Add(new TextBlock { Text = label }); field.Children.Add(input); amounts.Children.Add(field);
        }
        CountField("Currency ($)", _bills); CountField("Coins ($)", _coins); CountField("Checks / equivalents ($)", _checks);
        _verifyPanel.Children.Add(amounts); _verifyPanel.Children.Add(_attested); _verifyPanel.Children.Add(_verifyStatus);
        var verifyActions = new WrapPanel(); verifyActions.Children.Add(_back); verifyActions.Children.Add(_commit); _verifyPanel.Children.Add(verifyActions);
        var verifyScroll = new ScrollViewer { Content = _verifyPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        // Collapse the host as well so it does not intercept selection-stage input.
        _verifyHost = verifyScroll; stages.Children.Add(verifyScroll);
        _printPanel.Children.Add(_printSummary);
        _printPanel.Children.Add(new TextBlock { Text = "Print the deposit slip, then continue to the daily binder or finish. The slip remains a test proof, not valid bank stock.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) });
        var printActions = new WrapPanel(); foreach (var b in new[] { _printSlip, _binder, _finish }) printActions.Children.Add(b); _printPanel.Children.Add(printActions); stages.Children.Add(_printPanel);
        _prepareTab = new TabItem { Header = "Prepare deposit", Content = stages }; tabs.Items.Add(_prepareTab);
        var history = new DockPanel { Margin = new Thickness(8) }; var historyButtons = new WrapPanel(); foreach (var b in new[] { _historyRefresh, _older, _preview, _resume, _ack }) historyButtons.Children.Add(b); DockPanel.SetDock(historyButtons, Dock.Top); history.Children.Add(historyButtons);
        Col(_history, "Group", "GroupLabel", 100, minWidth: 90);
        Col(_history, "Date", "DateLabel", 90, minWidth: 82);
        Col(_history, "Fund", "Fund", 85, minWidth: 75);
        Col(_history, "Reference", "Reference", 1.2, flexible: true, minWidth: 80);
        Col(_history, "Prepared by", "PreparedByLabel", 1, flexible: true, minWidth: 90);
        Col(_history, "Verified by", "VerifiedByLabel", 1, flexible: true, minWidth: 85);
        Col(_history, "Instruments", "InstrumentCount", 90, minWidth: 85);
        Col(_history, "Total", "Total", 115, "C2", minWidth: 100);
        history.Children.Add(_history);
        _historyTab = new TabItem { Header = "Deposit history", Content = history }; tabs.Items.Add(_historyTab);
        _available.SelectionChanged += (_, _) => Update(); _history.SelectionChanged += (_, _) => Update(); _date.SelectedDateChanged += (_, _) => Update();
        _fund.SelectionChanged += async (_, _) => { if (_loaded && !_busy && _pending == null && !_recoveryFault) await Run(() => LoadPending(false)); };
        _refresh.Click += async (_, _) => await Run(() => LoadPending(false)); _next.Click += async (_, _) => await Run(() => LoadPending(true));
        _all.Click += (_, _) => _available.SelectAll(); _clear.Click += (_, _) => _available.UnselectAll();
        _finalize.Click += (_, _) => StartVerify(); _recover.Click += async (_, _) => await Run(Resolve);
        _back.Click += (_, _) => { _step = 0; _status.Text = "Select physical funds for deposit."; Update(); };
        _commit.Click += async (_, _) => await Run(Prepare);
        _bills.TextChanged += (_, _) => Update(); _coins.TextChanged += (_, _) => Update(); _checks.TextChanged += (_, _) => Update(); _attested.Checked += (_, _) => Update(); _attested.Unchecked += (_, _) => Update();
        _printSlip.Click += async (_, _) => await Run(() => { if (_prepared is { } doc && _countConfirmed) DepositTicketProof.Show(this, doc, true, result => _status.Text = result); return Task.CompletedTask; });
        _finish.Click += (_, _) => Close();
        _binder.Click += async (_, _) =>
        {
            bool completed = false;
            await Run(() => { completed = IndependentBinderWindow.Show(this, false); return Task.CompletedTask; });
            if (completed) DialogResult = true; // Run has released its busy guard; return to receipt entry.
        };
        _ack.Click += async (_, _) => await Run(async () => { if (_history.SelectedItem is DepositHistory h) { var doc = await GetDocument($"/pos/deposits/{h.GroupId}"); if (doc == null || doc.GroupId != h.GroupId) throw new InvalidDataException(); DepositEvidence.Show(this, doc); } });
        _historyRefresh.Click += async (_, _) => await Run(() => LoadHistory(false)); _older.Click += async (_, _) => await Run(() => LoadHistory(true));
        _preview.Click += async (_, _) => await Run(async () => { if (_history.SelectedItem is DepositHistory h) { var doc = await GetDocument($"/pos/deposits/{h.GroupId}"); if (doc == null || doc.GroupId != h.GroupId) throw new InvalidDataException(); DepositItemization.Show(this, doc); } });
        _resume.Click += async (_, _) => await Run(async () =>
        {
            if (_history.SelectedItem is not DepositHistory h) return;
            var doc = await GetDocument($"/pos/deposits/{h.GroupId}");
            if (doc == null || doc.GroupId != h.GroupId) throw new InvalidDataException("Prepared deposit unavailable.");
            GuidedDepositWizard.Complete(this, doc);
            await LoadHistory(false);
        });
        Loaded += async (_, _) => { if (_loaded) return; _loaded = true; await Run(Initialize); };
        Closing += (_, e) => { if (_busy) e.Cancel = true; }; Closed += (_, _) => _lease?.Dispose(); Update();
    }
    private string Fund => (string?)_fund.SelectedItem ?? "Trust";
    private DepositInstrument[] Selected => _available.SelectedItems.Cast<DepositInstrument>().ToArray();
    private void Update()
    {
        if (_selectPanel == null || _historyTab == null) return;
        var picked = Selected; var cash = picked.Where(x => x.Method == "Cash").Sum(x => x.Amount); var checks = picked.Where(x => x.Method != "Cash").Sum(x => x.Amount);
        _totals.Text = $"{picked.Length} selected   |   Cash {cash:C2}   |   Checks / equivalents {checks:C2}   |   TOTAL {cash + checks:C2}";
        bool edit = _step == 0 && _loaded && !_busy && !_recoveryFault && _pending == null && _lease != null;
        _fund.IsEnabled = _date.IsEnabled = _reference.IsEnabled = _available.IsEnabled = _refresh.IsEnabled = edit;
        _next.IsEnabled = edit && _rows.Length == 200; _all.IsEnabled = _clear.IsEnabled = edit && _rows.Length > 0;
        _finalize.IsEnabled = edit && picked.Length is >= 1 and <= 200 && _date.SelectedDate is DateTime d && picked.All(x => x.Fund == Fund && x.ReceiptDate <= DateOnly.FromDateTime(d));
        _finalize.IsEnabled &= CanVerify;
        _selectPanel.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        _verifyHost.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        _printPanel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        _stage.Text = _step switch { 1 => "2 · Verify funds", 2 => "3 · Print deposit slip", _ => "1 · Select physical funds" };
        _historyTab.IsEnabled = _step == 0 && _pending == null && !_recoveryFault;
        _recover.Visibility = _pending != null && !_recoveryFault ? Visibility.Visible : Visibility.Collapsed;
        _next.Visibility = _rows.Length == 200 ? Visibility.Visible : Visibility.Collapsed;
        bool amountsAgree = _step == 1 && Verified(out _);
        _commit.IsEnabled = amountsAgree && !_busy && _pending == null && CanVerify;
        _verifyStatus.Text = amountsAgree ? "Counts agree. Ready to prepare." : "Enter matching counts and confirm instrument comparison.";
        _back.IsEnabled = !_busy && _pending == null;
        _printSlip.IsEnabled = !_busy && _countConfirmed && _prepared != null && Has("deposit.read");
        _binder.IsEnabled = !_busy && _countConfirmed && Has("receipt.read") && Has("deposit.read") && Has("deposit.print");
        _finish.IsEnabled = !_busy;
        _ack.IsEnabled = !_busy && _history.SelectedItem is DepositHistory && Has("deposit.evidence.read");
        _resume.IsEnabled = !_busy && _lease != null && _history.SelectedItem is DepositHistory;
        _recover.IsEnabled = !_busy && !_recoveryFault && _pending != null && _lease != null;
        _historyRefresh.IsEnabled = !_busy && _lease != null; _older.IsEnabled = _historyRefresh.IsEnabled && _historyRows.Length == 100; _preview.IsEnabled = _historyRefresh.IsEnabled && _history.SelectedItem is DepositHistory;
    }
    private async Task Run(Func<Task> action)
    {
        if (_busy) return; _busy = true; Update();
        try { await action(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Deposit operation: " + ex.GetType().Name); _status.Text = _pending != null ? (_depositConfirmed ? "Deposit prepared; cash verification not confirmed. Resume pending deposit; do not prepare it again." : "Deposit outcome not confirmed. Resume pending deposit; do not prepare it again.") : (_prepared != null ? "Deposit is prepared. Document operation unavailable; retry printing or use history." : "Operation unavailable. Refresh or reopen Deposit Builder."); if (_pending != null) { _step = 0; _tabs.SelectedItem = _prepareTab; } }
        finally { _busy = false; Update(); }
    }
    private async Task Initialize()
    {
        try
        {
            if (!_owner.StartsWith("staff:", StringComparison.Ordinal) || !long.TryParse(_owner[6..], out var staffId) || staffId <= 0) throw new InvalidDataException("Invalid staff scope");
            if (File.Exists(Path.Combine(LegacyRoot, "pending.json"))) { _recoveryFault = true; _status.Text = "Unresolved legacy deposit recovery. Administrator review required before preparing deposits. Do not delete the recovery file."; return; }
            Directory.CreateDirectory(Root); _lease = new FileStream(Path.Combine(Root, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (File.Exists(PendingFile))
            {
                _pending = JsonSerializer.Deserialize<DepositRequest>(File.ReadAllText(PendingFile), Json) ?? throw new InvalidDataException();
                if (_pending.VerifiedCash is { } recovered && (recovered.Currency < 0 || recovered.Coins < 0 || recovered.Currency != decimal.Truncate(recovered.Currency) || recovered.Coins != decimal.Round(recovered.Coins, 2))) throw new InvalidDataException("Invalid saved verification.");
                if (_pending.RequestKey == Guid.Empty || _pending.WorkstationUser != _owner || _pending.Fund is not ("Trust" or "Operating") || _pending.Selection is null || _pending.Selection.Length is < 1 or > 200 || _pending.Selection.Any(x => x.ReceiptId <= 0 || x.LineNo <= 0) || _pending.Selection.Distinct().Count() != _pending.Selection.Length) throw new InvalidDataException();
            }
        }
        catch { _recoveryFault = true; _status.Text = "Recovery storage unavailable or invalid. Close other Deposit Builder instances. Do not delete the recovery file to bypass this check."; return; }
        if (_pending != null) await Resolve(); else { await LoadPending(false); await LoadHistory(false); }
    }
    private async Task LoadPending(bool next)
    {
        string uri = "/pos/deposits/pending?fund=" + Fund;
        if (next && _rows.Length > 0) { var last = _rows[^1]; uri += $"&afterReceipt={last.ReceiptId}&afterLine={last.LineNo}"; }
        _available.UnselectAll(); _rows = []; _available.ItemsSource = _rows;
        var result = await Http.GetFromJsonAsync<DepositPage<DepositInstrument>>(uri) ?? throw new InvalidDataException();
        if (!result.TestOnly || result.Items is null || result.Items.Length > 200 || result.Items.Any(x => x.Fund != Fund || x.Amount <= 0 || x.ReceiptId <= 0 || x.LineNo <= 0) || result.Items.Select(x => (x.ReceiptId, x.LineNo)).Distinct().Count() != result.Items.Length) throw new InvalidDataException();
        _available.UnselectAll(); _rows = result.Items; _available.ItemsSource = _rows; _status.Text = $"{_rows.Length} available {Fund} physical instruments · Card payments appear in the daily binder.";
        if (_date.SelectedDate is DateTime date) foreach (var row in _rows.Where(x => x.ReceiptDate <= DateOnly.FromDateTime(date))) _available.SelectedItems.Add(row);
    }
    private async Task LoadHistory(bool older)
    {
        var uri = "/pos/deposits" + (older && _historyRows.Length > 0 ? $"?before={_historyRows.Min(x => x.GroupId)}" : "");
        var result = await Http.GetFromJsonAsync<DepositPage<DepositHistory>>(uri) ?? throw new InvalidDataException();
        if (!result.TestOnly || result.Items is null || result.Items.Length > 100) throw new InvalidDataException();
        _historyRows = result.Items; _history.ItemsSource = _historyRows;
    }
    private static async Task<DepositDocument?> GetDocument(string uri)
    {
        using var response = await Http.GetAsync(uri);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode(); var doc = await response.Content.ReadFromJsonAsync<DepositDocument>() ?? throw new InvalidDataException(); doc.Validate(); return doc;
    }
    private void StartVerify()
    {
        if (!_finalize.IsEnabled) return;
        var picked = _verifySelection = Selected; _verifyGrid.ItemsSource = picked; var cash = picked.Where(x => x.Method == "Cash").Sum(x => x.Amount); var checks = picked.Where(x => x.Method != "Cash").Sum(x => x.Amount);
        _verifySummary.Text = $"{Fund} · {_date.SelectedDate:MM/dd/yyyy}\n{picked.Length} instruments · Cash {cash:C2} · Checks {checks:C2} · Total {cash + checks:C2}\nEnter actual counted amounts. Preparing records this verification permanently.";
        _bills.Text = _coins.Text = cash == 0 ? "0.00" : ""; _checks.Text = checks == 0 ? "0.00" : ""; _attested.IsChecked = false;
        _step = 1; _status.Text = "Verify the physical funds before preparing."; Update();
    }
    private bool Verified(out GuidedCash? count)
    {
        count = null; var picked = _verifySelection;
        bool Amount(string text, out decimal value) => decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.GetCultureInfo("en-US"), out value) && value >= 0 && decimal.Round(value, 2) == value;
        if (!Amount(_bills.Text, out var bills) || !Amount(_coins.Text, out var coins) || !Amount(_checks.Text, out var checks) || bills != decimal.Truncate(bills) || _attested.IsChecked != true || picked.Length == 0) return false;
        var cash = picked.Where(x => x.Method == "Cash").Sum(x => x.Amount);
        if (bills > cash || coins > cash || bills + coins != cash || checks != picked.Where(x => x.Method != "Cash").Sum(x => x.Amount)) return false;
        count = new GuidedCash(bills, coins); return true;
    }
    private async Task Prepare()
    {
        if (_step != 1 || _pending != null || _recoveryFault || _lease == null || !CanVerify || _date.SelectedDate is not DateTime date || !Verified(out var counted)) return;
        var picked = _verifySelection; var day = DateOnly.FromDateTime(date);
        if (picked.Length is < 1 or > 200 || picked.Any(x => x.Fund != Fund || x.ReceiptDate > day)) return;
        _depositConfirmed = _countConfirmed = false;
        var request = new DepositRequest(Guid.NewGuid(), Fund, day, _reference.Text.Trim(), _owner, picked.Select(x => new DepositKey(x.ReceiptId, x.LineNo)).OrderBy(x => x.ReceiptId).ThenBy(x => x.LineNo).ToArray(), counted);
        string temp = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".tmp");
        try { using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { JsonSerializer.Serialize(file, request, Json); file.Flush(true); } File.Move(temp, PendingFile); _pending = request; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        await Resolve();
    }
    private async Task Resolve()
    {
        var request = _pending ?? throw new InvalidOperationException(); if (TickXLogin.DraftScope != _owner) throw new InvalidOperationException("Original operator required."); string path = $"/pos/deposits/by-key/{request.RequestKey}";
        var doc = await GetDocument(path);
        if (doc == null)
        {
            if (request.VerifiedCash != null && !CanVerify) throw new InvalidOperationException("Original verification permissions required.");
            using var response = await Http.PostAsJsonAsync("/pos/deposits/finalize", new { request.RequestKey, request.Fund, request.DepositDate, request.Reference, request.WorkstationUser, request.Selection }, Json);
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
            {
                doc = await GetDocument(path);
                if (doc == null) { File.Delete(PendingFile); _pending = null; _step = 0; await LoadPending(false); await LoadHistory(false); _status.Text = "Deposit rejected by server; no group confirmed. Refresh and review the selection."; return; }
            }
            else
            {
                response.EnsureSuccessStatusCode(); var reply = await response.Content.ReadFromJsonAsync<DepositReply>() ?? throw new InvalidDataException();
                if (!reply.TestOnly || reply.RequestKey != request.RequestKey || reply.GroupId <= 0 || reply.Status != "prepared") throw new InvalidDataException();
                doc = await GetDocument(path); if (doc == null || doc.GroupId != reply.GroupId) throw new InvalidDataException();
            }
        }
        doc.Match(request); _depositConfirmed = true;
        if (request.VerifiedCash is { } counted)
        {
            if (!CanVerify || counted.Currency < 0 || counted.Coins < 0 || counted.Currency != decimal.Truncate(counted.Currency) || counted.Coins != decimal.Round(counted.Coins, 2) || counted.Currency > doc.CashTotal || counted.Coins > doc.CashTotal || counted.Currency + counted.Coins != doc.CashTotal)
                throw new InvalidDataException("Verified count invalid or original operator permissions unavailable.");
            // Keep the durable preparation marker through both commits. On recovery read the
            // authoritative count first; never overwrite or ask for a second attestation.
            var review = await FinancialCorrections.LoadDeposit(doc); DepositItemization.ValidateReview(doc, review);
            if (review.Returns.Length != 0) throw new InvalidOperationException("Return recorded; administrator review required.");
            var state = await DepositEvidence.Load(doc);
            if (state.CashCount == null) state = await DepositEvidence.SaveCount(doc, counted.Currency, counted.Coins);
            if (state.CashCount is not { } saved || saved.Currency != counted.Currency || saved.Coins != counted.Coins || saved.WorkstationUser != _owner)
                throw new InvalidDataException("Saved count does not match original verification; administrator review required.");
            _countConfirmed = true;
        }
        File.Delete(PendingFile); _pending = null; _available.UnselectAll(); _rows = []; _available.ItemsSource = _rows; _reference.Clear();
        _prepared = doc;
        if (request.VerifiedCash == null)
        {
            // Compatibility for requests created before OR-01, with no durable count.
            GuidedDepositWizard.Complete(this, doc);
            _step = 0; await LoadPending(false); await LoadHistory(false); return;
        }
        _step = 2; _tabs.SelectedItem = _prepareTab;
        _printSummary.Text = $"{doc.GroupLabel} · Deposit prepared\n{doc.Total:C2} · {doc.InstrumentCount} instruments\nCash verification saved.";
        _status.Text = "Deposit prepared. Print the slip, then finish or continue to binder.";
    }
}
