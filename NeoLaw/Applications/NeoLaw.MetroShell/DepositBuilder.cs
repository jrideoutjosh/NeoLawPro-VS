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
            window.ShowDialog();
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
internal sealed record DepositRequest(Guid RequestKey, string Fund, DateOnly DepositDate, string Reference, string WorkstationUser, DepositKey[] Selection);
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
    private GuidedCash? _guidedCash;
    private bool _guidedCommit = true;
    private readonly Button _legacyPrepare = Btn("Classic prepare…"), _resume = Btn("Resume / finish…");
    private bool _busy, _loaded, _recoveryFault;
    private readonly ComboBox _fund = new() { Width = 125, ItemsSource = new[] { "Trust", "Operating" }, SelectedIndex = 0 };
    private readonly DatePicker _date = new();
    private readonly TextBox _reference = new() { Width = 220, MaxLength = 200 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
    private readonly TextBlock _totals = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly DataGrid _available = MakeGrid(DataGridSelectionMode.Extended), _history = MakeGrid(DataGridSelectionMode.Single);
    private readonly Button _refresh = Btn("Refresh"), _next = Btn("Next 200"), _all = Btn("Select page"), _clear = Btn("Clear selection"), _finalize = Btn("Next: Verify…"), _recover = Btn("Recover / retry"), _historyRefresh = Btn("History refresh"), _older = Btn("Older 100"), _preview = Btn("Preview / reprint");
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
        _owner = owner; Title = "NeoLaw · Deposit Builder · TEST ONLY"; Width = 1050; Height = 690; MaxWidth = SystemParameters.WorkArea.Width; MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(22, 35, 53)); Foreground = Brushes.White;
        _date.SelectedDate = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Central Standard Time").Date;
        var root = new DockPanel { Margin = new Thickness(14) };
        var header = new StackPanel(); header.Children.Add(new TextBlock { Text = "Prepare physical bank deposits · no bank posting or client credit", FontSize = 17, FontWeight = FontWeights.SemiBold }); header.Children.Add(_status); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var tabs = new TabControl(); root.Children.Add(tabs); Content = root;
        var builder = new DockPanel { Margin = new Thickness(8) }; var controls = new StackPanel();
        var fields = new WrapPanel();
        void Field(string label, FrameworkElement element) { fields.Children.Add(new TextBlock { Text = label, Foreground = Brushes.Black, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 4) }); element.Margin = new Thickness(0, 0, 12, 4); fields.Children.Add(element); }
        Field("Fund", _fund); Field("Deposit date", _date); Field("Optional reference", _reference); controls.Children.Add(fields);
        var buttons = new WrapPanel(); foreach (var b in new[] { _refresh, _next, _all, _clear, _finalize, _legacyPrepare, _recover }) buttons.Children.Add(b); controls.Children.Add(buttons);
        controls.Children.Add(new TextBlock { Text = "Select rows with Ctrl/Shift, or select this page. Changing pages clears the selection. Maximum 200 instruments per group.", Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap });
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
        tabs.Items.Add(new TabItem { Header = "Prepare deposit", Content = builder });
        var history = new DockPanel { Margin = new Thickness(8) }; var historyButtons = new WrapPanel(); foreach (var b in new[] { _historyRefresh, _older, _preview, _resume }) historyButtons.Children.Add(b); DockPanel.SetDock(historyButtons, Dock.Top); history.Children.Add(historyButtons);
        Col(_history, "Group", "GroupLabel", 100, minWidth: 90);
        Col(_history, "Date", "DateLabel", 90, minWidth: 82);
        Col(_history, "Fund", "Fund", 85, minWidth: 75);
        Col(_history, "Reference", "Reference", 1.2, flexible: true, minWidth: 80);
        Col(_history, "Prepared by", "PreparedByLabel", 1, flexible: true, minWidth: 90);
        Col(_history, "Verified by", "VerifiedByLabel", 1, flexible: true, minWidth: 85);
        Col(_history, "Instruments", "InstrumentCount", 90, minWidth: 85);
        Col(_history, "Total", "Total", 115, "C2", minWidth: 100);
        history.Children.Add(_history);
        tabs.Items.Add(new TabItem { Header = "Prepared deposit history", Content = history });
        _available.SelectionChanged += (_, _) => Update(); _history.SelectionChanged += (_, _) => Update(); _date.SelectedDateChanged += (_, _) => Update();
        _fund.SelectionChanged += async (_, _) => { if (_loaded && !_busy && _pending == null && !_recoveryFault) await Run(() => LoadPending(false)); };
        _refresh.Click += async (_, _) => await Run(() => LoadPending(false)); _next.Click += async (_, _) => await Run(() => LoadPending(true));
        _all.Click += (_, _) => _available.SelectAll(); _clear.Click += (_, _) => _available.UnselectAll();
        _finalize.Click += async (_, _) => await Run(() => Prepare(true)); _legacyPrepare.Click += async (_, _) => await Run(() => Prepare(false)); _recover.Click += async (_, _) => await Run(Resolve);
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
        var picked = Selected; var cash = picked.Where(x => x.Method == "Cash").Sum(x => x.Amount); var checks = picked.Where(x => x.Method != "Cash").Sum(x => x.Amount);
        _totals.Text = $"{picked.Length} selected   |   Cash {cash:C2}   |   Checks / equivalents {checks:C2}   |   TOTAL {cash + checks:C2}";
        bool edit = _loaded && !_busy && !_recoveryFault && _pending == null && _lease != null;
        _fund.IsEnabled = _date.IsEnabled = _reference.IsEnabled = _available.IsEnabled = _refresh.IsEnabled = edit;
        _next.IsEnabled = edit && _rows.Length == 200; _all.IsEnabled = _clear.IsEnabled = edit && _rows.Length > 0;
        _finalize.IsEnabled = edit && picked.Length is >= 1 and <= 200 && _date.SelectedDate is DateTime d && picked.All(x => x.Fund == Fund && x.ReceiptDate <= DateOnly.FromDateTime(d));
        _legacyPrepare.IsEnabled = _finalize.IsEnabled;
        _resume.IsEnabled = !_busy && _lease != null && _history.SelectedItem is DepositHistory;
        _recover.IsEnabled = !_busy && !_recoveryFault && _pending != null && _lease != null;
        _historyRefresh.IsEnabled = !_busy && _lease != null; _older.IsEnabled = _historyRefresh.IsEnabled && _historyRows.Length == 100; _preview.IsEnabled = _historyRefresh.IsEnabled && _history.SelectedItem is DepositHistory;
    }
    private async Task Run(Func<Task> action)
    {
        if (_busy) return; _busy = true; Update();
        try { await action(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Deposit operation: " + ex.GetType().Name); _status.Text = _pending != null ? $"Outcome unresolved. Retained request {_pending.RequestKey}; use Recover / retry." : "Operation unavailable. Refresh or reopen Deposit Builder; no new deposit is confirmed."; }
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
        _available.UnselectAll(); _rows = result.Items; _available.ItemsSource = _rows; _status.Text = $"{_rows.Length} available {Fund} instruments on this page · TEST ONLY";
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
    private async Task Prepare(bool guided)
    {
        if (_pending != null || _recoveryFault || _lease == null || _date.SelectedDate is not DateTime date) return;
        var picked = Selected; var day = DateOnly.FromDateTime(date);
        if (picked.Length is < 1 or > 200 || picked.Any(x => x.Fund != Fund || x.ReceiptDate > day)) return;
        _guidedCash = null; _guidedCommit = guided;
        if (guided)
        {
            _guidedCash = GuidedDepositWizard.VerifyAndReview(this, Fund, day, _reference.Text.Trim(), picked);
            if (_guidedCash == null) { _guidedCommit = false; return; }
        }
        else if (MessageBox.Show(this, $"Prepare {Fund} deposit of {picked.Sum(x => x.Amount):C2} from {picked.Length} instruments?\nTEST ONLY. This does not confirm bank receipt.", "Confirm deposit preparation", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var request = new DepositRequest(Guid.NewGuid(), Fund, day, _reference.Text.Trim(), _owner, picked.Select(x => new DepositKey(x.ReceiptId, x.LineNo)).OrderBy(x => x.ReceiptId).ThenBy(x => x.LineNo).ToArray());
        string temp = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".tmp");
        try { using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { JsonSerializer.Serialize(file, request, Json); file.Flush(true); } File.Move(temp, PendingFile); _pending = request; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        await Resolve();
    }
    private async Task Resolve()
    {
        var request = _pending ?? throw new InvalidOperationException(); string path = $"/pos/deposits/by-key/{request.RequestKey}";
        var doc = await GetDocument(path);
        if (doc == null)
        {
            using var response = await Http.PostAsJsonAsync("/pos/deposits/finalize", request, Json);
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
            {
                doc = await GetDocument(path);
                if (doc == null) { File.Delete(PendingFile); _pending = null; _guidedCash = null; _guidedCommit = false; await LoadPending(false); await LoadHistory(false); _status.Text = "Deposit rejected by server; no group confirmed. Refresh and review the selection."; return; }
            }
            else
            {
                response.EnsureSuccessStatusCode(); var reply = await response.Content.ReadFromJsonAsync<DepositReply>() ?? throw new InvalidDataException();
                if (!reply.TestOnly || reply.RequestKey != request.RequestKey || reply.GroupId <= 0 || reply.Status != "prepared") throw new InvalidDataException();
                doc = await GetDocument(path); if (doc == null || doc.GroupId != reply.GroupId) throw new InvalidDataException();
            }
        }
        doc.Match(request); File.Delete(PendingFile); _pending = null; _available.UnselectAll(); _rows = []; _available.ItemsSource = _rows; _reference.Clear();
        _status.Text = $"{doc.GroupLabel} prepared · {doc.Total:C2}. Bank reconciliation pending.";
        var counted = _guidedCash; bool guided = _guidedCommit;
        _guidedCash = null; _guidedCommit = true;
        try { if (guided) GuidedDepositWizard.Complete(this, doc, counted); else DepositItemization.Show(this, doc); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Deposit preview: " + ex.GetType().Name); MessageBox.Show(this, $"{doc.GroupLabel} is prepared. Reopen it from history to print; do not prepare it again.", "Itemization unavailable", MessageBoxButton.OK, MessageBoxImage.Warning); }
        try { await LoadPending(false); await LoadHistory(false); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Deposit refresh: " + ex.GetType().Name); _status.Text = $"{doc.GroupLabel} confirmed · {doc.Total:C2}. Refresh unavailable; use history when connected. Do not prepare again."; return; }
        _status.Text = $"{doc.GroupLabel} prepared · {doc.Total:C2}. Bank reconciliation pending.";
    }
}
