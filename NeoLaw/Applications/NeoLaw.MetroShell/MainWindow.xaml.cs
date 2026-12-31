using System.Text.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NeoLaw.MetroShell;

public sealed class ReceiptAllocationDraft
{
    internal bool IsEditorRow { get; init; }
    public long ClientId { get; set; }
    public long? MatterId { get; set; }
    public string MatterDisplay { get; set; } = "";
    public long? AttorneyId { get; set; }
    public string AttorneyInitials { get; set; } = "";
    public string Purpose { get; set; } = "";
    public decimal Amount { get; set; }
    public string Account { get; set; } = "Trust";
    public string AmountDisplay => Amount.ToString("C2");
    public string AllocationDetailDisplay =>
        string.Join(" · ",
            new[] { AttorneyInitials, Account, Purpose }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
}

public sealed class PaymentInstrumentDraft
{
    internal bool IsEditorRow { get; init; }
    public string Method { get; set; } = "";

    public decimal Amount { get; set; }

    public string Reference { get; set; } = "";
    public string PayerName { get; set; } = "";
    public bool IsThirdPartyPayer { get; set; }

    public string AmountDisplay =>
        Amount.ToString("C2");

    public string MethodDisplay =>
        (string.IsNullOrWhiteSpace(Reference) ? Method : $"{Method} · {Reference}") +
        (IsThirdPartyPayer ? $" · From {PayerName}" : "");
}

public partial class MainWindow : Window
{
    private sealed class TileInfo
    {
        public required string Id { get; init; }
        public required string Label { get; set; }
        public required string Icon { get; init; }
        public required string Color { get; init; }
        public required string Size { get; set; } // standard, wide, small
        public string? Hint { get; init; }
        public List<TileInfo>? Members { get; set; }
        public bool IsFolder => Members is { Count: > 0 };
    }

    private readonly List<TileInfo> _commands =
    [
        new() { Id = "new", Label = "New receipt", Icon = "＋", Color = "#185A75", Size = "standard", Hint = "Open a fresh draft" },
        new() { Id = "clear", Label = "Clear", Icon = "↺", Color = "#285373", Size = "small" },
        new() { Id = "find", Label = "Find", Icon = "⌕", Color = "#285373", Size = "small" },
        new() { Id = "print", Label = "Print", Icon = "▤", Color = "#285373", Size = "small" },
        new() { Id = "reprint", Label = "Reprint", Icon = "⎙", Color = "#285373", Size = "small" },
        new() { Id = "tenders", Label = "Payment instruments", Icon = "▦", Color = "#145E61", Size = "wide", Hint = "Cash  ·  Check  ·  Card" },
        new() { Id = "deposits", Label = "Deposits", Icon = "▣", Color = "#235C58", Size = "standard", Hint = "2 to prepare" },
        new() { Id = "approvals", Label = "Approvals", Icon = "✓", Color = "#6C562F", Size = "standard", Hint = "3 awaiting review" }
    ];

    private readonly ObservableCollection<PaymentInstrumentDraft> _tenders = new();
    private readonly ObservableCollection<ReceiptAllocationDraft> _allocations = new();
    private readonly DispatcherTimer _liveTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly List<FrameworkElement> _liveBackFaces = [];
    private readonly List<(string Name, string Icon, string Detail, string Color)> _workspaces =
    [
        ("Receipts", "▤", "New & recent", "#1E6381"),
        ("Deposits", "▣", "2 awaiting", "#196B64"),
        ("Trust ledger", "≡", "Balances", "#594B80"),
        ("Approvals", "✓", "3 pending", "#80612E"),
        ("Closeout", "◷", "Session", "#335471")
    ];
    // Prototype directory integration: the connector listens on loopback only.
    private static readonly HttpClient DirectoryHttp = new(TickXLogin.CreateProtectedHandler())
    {
        BaseAddress = new Uri("http://127.0.0.1:8765"),
        Timeout = TimeSpan.FromSeconds(8)
    };
    private static readonly HttpClient ConnectorHealthHttp = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    })
    {
        BaseAddress = new Uri("http://127.0.0.1:8765"),
        Timeout = TimeSpan.FromSeconds(8)
    };
    private sealed record ClientHit(long Id, string Name, string? OriginalName = null, bool NeedsNameReview = false);
    private sealed record MatterHit(long Id, string Display, long? ResponsibleAttorneyId, string? ResponsibleAttorneyName);
    private sealed record ContactSummary(long Id, string Address, string Phone);
    private sealed record AttorneyHit(long Id, string Initials, string FullName, long? ClioUserId);
    private CancellationTokenSource? _clientSearch;
    private CancellationTokenSource? _matterSearch;
    private List<AttorneyHit> _attorneys = [];
    private long? _selectedClientId;
    private long? _selectedMatterId;
    private bool _settingSelection;

    private bool _ribbonPinned;
    private double _unpinnedMinHeight;
    private double _ribbonHeightAdded;
    private bool _navCompact;
    private bool _liveRevealed;
    private string _currentTab = "Home";
    private Point _dragOrigin;
    private TileInfo? _dragSource;
    private int _folderSequence;

    // Stored rows are earlier entries in a compound receipt. The visible editors
    // are the final (or only) entries and are never implicitly inserted twice.
    private List<ReceiptAllocationDraft> _effectiveAllocations = new();
    private List<PaymentInstrumentDraft> _effectiveTenders = new();
    private ReceiptAllocationDraft? _visibleAllocation;
    private PaymentInstrumentDraft? _visibleTender;
    private bool _refreshQueued;
    private decimal TotalAllocated => _effectiveAllocations.Sum(a => a.Amount);
    private decimal TotalReceived => _tenders.Sum(t => t.Amount) +
        (TryMoney(AmountInput.Text, out var amount) ? amount : 0m);
    private decimal TotalTrust => _effectiveAllocations.Where(a => a.Account == "Trust").Sum(a => a.Amount);
    private decimal TotalOperating => _effectiveAllocations.Where(a => a.Account == "Operating").Sum(a => a.Amount);
    private decimal ReceiptDifference => TotalReceived - TotalAllocated;
    private bool IsReceiptBalanced => ValidateReceiptDraft() is null;

    private static bool TryMoney(string text, out decimal amount) =>
        decimal.TryParse(text, NumberStyles.Currency, CultureInfo.CurrentCulture, out amount)
        && amount > 0m && decimal.Round(amount, 2) == amount;

    private void CurrencyInput_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Do not reformat while typing, or round invalid fractional cents.
        if (sender is TextBox input && TryMoney(input.Text, out var amount))
            input.Text = amount.ToString("C2", CultureInfo.CurrentCulture);
    }

    private bool HasTenderInput => MethodInput.SelectedItem is not null ||
        !string.IsNullOrWhiteSpace(AmountInput.Text) || !string.IsNullOrWhiteSpace(ReferenceInput.Text) || _thirdPartyName.Length > 0;
    private bool HasAllocationInput => _selectedMatterId.HasValue ||
        !string.IsNullOrWhiteSpace(MatterInput.Text) || !string.IsNullOrWhiteSpace(AllocationPurposeInput.Text);

    private PaymentInstrumentDraft? ReadVisibleTender()
    {
        if (!_selectedClientId.HasValue ||
            MethodInput.SelectedItem is not ComboBoxItem item || item.Content is not string method ||
            !TryMoney(AmountInput.Text, out var amount)) return null;
        var reference = ReferenceInput.Text.Trim();
        if (method != "Cash" && reference.Length == 0) return null;
        return new PaymentInstrumentDraft { IsEditorRow = true, Method = method, Amount = amount, Reference = reference, PayerName = CurrentPayerName, IsThirdPartyPayer = _thirdPartyName.Length > 0 };
    }

    private ReceiptAllocationDraft? ReadVisibleAllocation(decimal amount)
    {
        if (!_selectedClientId.HasValue ||
            (!string.IsNullOrWhiteSpace(MatterInput.Text) && !_selectedMatterId.HasValue) ||
            AttorneyInput.SelectedItem is not AttorneyHit attorney ||
            string.IsNullOrWhiteSpace(AllocationPurposeInput.Text) || amount <= 0m ||
            (TrustRadio.IsChecked != true && OperatingRadio.IsChecked != true)) return null;
        return new ReceiptAllocationDraft
        {
            IsEditorRow = true,
            ClientId = _selectedClientId.Value,
            MatterId = _selectedMatterId,
            MatterDisplay = _selectedMatterId.HasValue ? MatterInput.Text : "Client account — no matter",
            AttorneyId = attorney.Id,
            AttorneyInitials = attorney.Initials,
            Purpose = AllocationPurposeInput.Text.Trim(),
            Amount = amount,
            Account = TrustRadio.IsChecked == true ? "Trust" : "Operating"
        };
    }

    private void QueueDraftRefresh()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _refreshQueued = false;
            UpdateAllocationSummary();
        }));
    }

    public MainWindow()
    {
        NeoLaw.SharedUI.NeoLawWindowTheme.InstallToolTips();
        InitializeComponent();
        NeoLaw.SharedUI.NeoLawWindowTheme.Attach(this);
        ClientInput.ToolTip = "Search real Clio contacts (2+ characters)";
        MatterInput.ToolTip = "Select a client first. Matter is optional.";
        UpdateAllocationSummary();
        RefreshReceiptDate();
        AllocationEditorToggle.Checked += (_, _) =>
        {
            if (_allocations.Count > 0 && !HasAllocationInput)
            {
                RestorePreviousAllocation();
                AllocationEditorToggle.IsChecked = false;
            }
        };
        AllocationListHandle.Checked += (_, _) => OpenList(true, AllocationListHandle);
        InstrumentListHandle.Checked += (_, _) => OpenList(false, InstrumentListHandle);
        AllocationListHandle.Unchecked += (_, _) => AllocationListPopup.IsOpen = false;
        InstrumentListHandle.Unchecked += (_, _) => InstrumentListPopup.IsOpen = false;
        AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((s, e) => ClearValidationFor(e.OriginalSource)));
        AddHandler(ComboBox.SelectionChangedEvent, new SelectionChangedEventHandler((s, e) => ClearValidationFor(e.OriginalSource)));
        AddHandler(RadioButton.CheckedEvent, new RoutedEventHandler((s, e) => ClearValidationFor(e.OriginalSource)));
        // Refresh after the existing selection handlers have updated their IDs.
        AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((s, e) => QueueDraftRefresh()));
        AddHandler(ComboBox.SelectionChangedEvent, new SelectionChangedEventHandler((s, e) => QueueDraftRefresh()));
        AddHandler(RadioButton.CheckedEvent, new RoutedEventHandler((s, e) => QueueDraftRefresh()));
        // A temporary ribbon stays open until an outside click or Escape, not mouse leave.
        PreviewMouseDown += (_, e) =>
        {
            if (e.ClickCount == 1) _skipRibbonClick = false;
            if (!_ribbonPinned && !TabArea.IsMouseOver && !RibbonFlyout.IsMouseOver)
                ShowRibbon(false);
        };
        Deactivated += (_, _) => { if (!_ribbonPinned) ShowRibbon(false); };
        _liveTimer.Tick += (_, _) => { RevealLiveTiles(); RefreshReceiptDate(); };
        _liveTimer.Start();
        RenderRibbon();
        RenderNavigation();
        ShowRibbon(false);
        AttorneyInput.IsEnabled = false;

        Loaded += async (_, _) =>
        {
            if (!await InitializePostingAsync()) return;
            _healthTimer.Start();
            _ = PollHealthAsync();
            _ = PollPostingHealthAsync();
            _draftTransition = true; IsEnabled = false;
            try { await LoadAttorneysAsync(); }
            finally { _draftTransition = false; IsEnabled = true; }
            if (_attorneys.Count > 0) await OfferRecoveryAsync();
            _draftTimer.Start();
        };
        _draftTimer.Tick += async (_, _) => await AutosaveDraftAsync();
        _healthTimer.Tick += async (_, _) => await Task.WhenAll(PollHealthAsync(), PollPostingHealthAsync());
        Closed += (_, _) => { _healthTimer.Stop(); _draftTimer.Stop(); _liveTimer.Stop(); _healthLifetime.Cancel(); _postingLease?.Dispose(); };
        Closing += OnDraftWindowClosing;
    }

    private Control? _validationControl;
    private Brush? _previousValidationBorder;

    private void RefreshReceiptDate() => ReceiptDateText.Text = DateTime.Today.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);

    private void UpdateListHandles()
    {
        UpdateListHandle(AllocationListHandle, AllocationListPopup, _effectiveAllocations.Count);
        UpdateListHandle(InstrumentListHandle, InstrumentListPopup, _effectiveTenders.Count);
        AddInstrumentButton.Content = _tenders.Count > 0 && !HasTenderInput ? "↶ Back" : "＋ Add";
        AllocationEditorToggle.Content = _allocations.Count > 0 && !HasAllocationInput
            ? "↶ Previous allocation" : "＋ Matter allocation";
    }

    private static void UpdateListHandle(ToggleButton handle, Popup popup, int count)
    {
        if (count < 2) { popup.IsOpen = false; handle.IsChecked = false; }
        handle.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        handle.Content = $"▤ {count}";
    }

    private void OpenList(bool allocation, FrameworkElement anchor)
    {
        var popup = allocation ? AllocationListPopup : InstrumentListPopup;
        var other = allocation ? InstrumentListPopup : AllocationListPopup;
        other.IsOpen = false;
        AllocationEditorToggle.IsChecked = false;
        popup.PlacementTarget = anchor;
        popup.IsOpen = true;
    }

    private void AllocationListPopup_Closed(object? sender, EventArgs e) => AllocationListHandle.IsChecked = false;
    private void InstrumentListPopup_Closed(object? sender, EventArgs e) => InstrumentListHandle.IsChecked = false;

    private void ShowValidationError(Control control, string title, string instruction)
    {
        ClearValidation();
        if (control != AllocationAmountInput) AllocationEditorToggle.IsChecked = false;
        _validationControl = control;
        _previousValidationBorder = control.BorderBrush;
        control.SetCurrentValue(Control.BorderBrushProperty, MakeBrush("#EF969B"));
        ValidationText.Text = title + ": " + instruction;
        ValidationPanel.Visibility = Visibility.Visible;
        StatusText.Text = title + " · " + instruction;
        control.Focus();
    }

    private void ClearValidationFor(object source)
    {
        if (ReferenceEquals(source, _validationControl) ||
            (_validationControl == TrustRadio && source == OperatingRadio)) ClearValidation();
    }

    private void ClearValidation()
    {
        if (_validationControl is not null)
            _validationControl.SetCurrentValue(Control.BorderBrushProperty, _previousValidationBorder);
        _validationControl = null;
        _previousValidationBorder = null;
        ValidationPanel.Visibility = Visibility.Collapsed;
    }

    private static Brush MakeBrush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    private void ShowRibbon(bool show)
    {
        RibbonFlyout.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        PinGlyph.Stroke = MakeBrush(_ribbonPinned ? "#78D3D0" : "#91A9BF");
        PinButton.ToolTip = _ribbonPinned ? "Unpin ribbon" : "Pin ribbon open";
    }

    private void ToggleRibbonPin()
    {

        _ribbonPinned = !_ribbonPinned;
        double ribbonHeight = RibbonFlyout.Height;
        RibbonLayoutRow.Height = new GridLength(_ribbonPinned ? ribbonHeight : 0);
        Grid.SetRowSpan(RibbonFlyout, _ribbonPinned ? 1 : 2);

        // Reserve layout space even when maximized. Grow the normal shell
        // by the ribbon height where the screen has room.
        if (_ribbonPinned)
        {
            _unpinnedMinHeight = MinHeight;
            double oldHeight = Height;
            double limit = Math.Max(oldHeight, SystemParameters.WorkArea.Height);
            double newHeight = Math.Min(oldHeight + ribbonHeight, limit);
            _ribbonHeightAdded = newHeight - oldHeight;
            MinHeight = Math.Min(_unpinnedMinHeight + ribbonHeight, newHeight);
            Height = newHeight;
            if (WindowState == WindowState.Normal &&
                Left >= SystemParameters.WorkArea.Left && Left < SystemParameters.WorkArea.Right &&
                Top + Height > SystemParameters.WorkArea.Bottom && Height <= SystemParameters.WorkArea.Height)
                Top = Math.Max(SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Bottom - Height);
        }
        else
        {
            MinHeight = _unpinnedMinHeight;
            Height = Math.Max(MinHeight, Height - _ribbonHeightAdded);
            _ribbonHeightAdded = 0;
        }
        ShowRibbon(_ribbonPinned || TabArea.IsMouseOver || RibbonFlyout.IsMouseOver);
    }

    private bool _skipRibbonClick;
    private void Tab_Click(object sender, RoutedEventArgs e)
    {

        if (sender is not Button { Tag: string name }) return;
        if (_skipRibbonClick) { _skipRibbonClick = false; return; }
        bool same = string.Equals(_currentTab, name, StringComparison.Ordinal);
        _currentTab = name;
        if (!same) RenderRibbon();
        ShowRibbon(_ribbonPinned || !same || RibbonFlyout.Visibility != Visibility.Visible);
    }
    private void Tab_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is Button { Tag: string name }) { _currentTab = name; RenderRibbon(); }
        ToggleRibbonPin();
        // Button may still raise Click on the second mouse release.
        _skipRibbonClick = true;
        e.Handled = true;
    }
    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        ToggleRibbonPin();
    }
    private void RenderRibbon()
    {
        RibbonTiles.Children.Clear();
        _liveBackFaces.Clear();
        if (_currentTab == "Deposits")
        {
            foreach (var tile in new[] {
                new TileInfo { Id = "prepare-deposit", Label = "Prepare deposit", Icon = "▣", Color = "#235C58", Size = "standard" },
                new TileInfo { Id = "daily-binder", Label = "Print Binder", Icon = "▤", Color = "#185A75", Size = "standard" },
                new TileInfo { Id = "binder-history", Label = "Binder History", Icon = "≡", Color = "#285373", Size = "standard" } })
            {
                var button = CreateTile(tile, false, true);
                button.ToolTip = tile.Label;
                RibbonTiles.Children.Add(button);
            }
            return;
        }
        var i = 0;
        while (i < _commands.Count)
        {
            // Four quarter-size tiles occupy one standard 2x2 footprint.
            if (_commands[i].Size == "small")
            {
                var small = _commands.Skip(i).TakeWhile(t => t.Size == "small").Take(4).ToList();
                var columns = new Grid { Width = 116, Height = 116, Margin = new Thickness(0, 0, 5, 0) };
                columns.ColumnDefinitions.Add(new ColumnDefinition());
                columns.ColumnDefinitions.Add(new ColumnDefinition());
                columns.RowDefinitions.Add(new RowDefinition());
                columns.RowDefinitions.Add(new RowDefinition());
                for (int j = 0; j < small.Count; j++)
                {
                    var button = CreateTile(small[j], true);
                    button.Margin = new Thickness(0, 0, 4, 4);
                    Grid.SetColumn(button, j % 2);
                    Grid.SetRow(button, j / 2);
                    columns.Children.Add(button);
                }
                RibbonTiles.Children.Add(columns);
                i += small.Count;
            }
            else
            {
                RibbonTiles.Children.Add(CreateTile(_commands[i], false));
                i++;
            }
        }
    }

    private Button CreateTile(TileInfo tile, bool small, bool inFolder = false)
    {
        var wide = tile.Size == "wide" && !inFolder;
        var width = small ? 54 : wide ? 234 : 116;
        var height = small ? 54 : 116;
        var face = new Grid { ClipToBounds = true };
        var front = new StackPanel { Margin = small ? new Thickness(4) : new Thickness(9), VerticalAlignment = VerticalAlignment.Stretch };
        front.Children.Add(new TextBlock
        {
            Text = tile.IsFolder ? "▦" : tile.Icon,
            FontFamily = new FontFamily("Segoe UI Symbol"),
            FontSize = small ? 20 : 31,
            Foreground = Brushes.White,
            HorizontalAlignment = small ? HorizontalAlignment.Center : HorizontalAlignment.Left
        });
        if (!small)
        {
            front.Children.Add(new TextBlock { Text = tile.Label, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
            if (!string.IsNullOrEmpty(tile.Hint))
                front.Children.Add(new TextBlock { Text = tile.Hint, FontSize = 10, Foreground = MakeBrush("#C2D9DF"), Margin = new Thickness(0, 4, 0, 0) });
        }
        else
            ToolTipService.SetToolTip(face, tile.Label);
        face.Children.Add(front);
        if (!small && tile.Hint is not null && !inFolder)
        {
            var shade = new Border
            {
                Background = MakeBrush("#263D50"),
                RenderTransform = new TranslateTransform(0, 120),
                Child = new StackPanel
                {
                    Margin = new Thickness(9, 15, 9, 5),
                    Children =
                    {
                        new TextBlock { Text = tile.Label.ToUpperInvariant(), FontSize = 10, Foreground = MakeBrush("#A9CBD6") },
                        new TextBlock { Text = tile.Hint, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) },
                        new TextBlock { Text = "Live tile reveal · sample", FontSize = 10, Foreground = MakeBrush("#A9CBD6"), Margin = new Thickness(0, 7, 0, 0) }
                    }
                }
            };
            face.Children.Add(shade);
            _liveBackFaces.Add(shade);
        }
        var button = new Button
        {
            Width = width,
            Height = height,
            Background = MakeBrush(tile.Color),
            BorderBrush = MakeBrush("#456072"),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Content = face,
            Margin = inFolder ? new Thickness(0, 0, 6, 6) : new Thickness(0, 0, 5, 0),
            Style = (Style)FindResource("PlainButton"),
            Tag = tile,
            AllowDrop = !inFolder,
            ToolTip = small ? tile.Label + " · drag to folder" : "Drag to rearrange or make a folder"
        };
        button.Click += (_, _) => ExecuteTile(tile);
        if (!inFolder)
        {
            button.PreviewMouseLeftButtonDown += (s, e) =>
            {
                _dragSource = tile;
                _dragOrigin = e.GetPosition(this);
            };
            button.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || _dragSource != tile) return;
                if ((e.GetPosition(this) - _dragOrigin).Length < SystemParameters.MinimumHorizontalDragDistance + 3) return;
                DragDrop.DoDragDrop(button, new DataObject(typeof(TileInfo), tile), DragDropEffects.Move);
                _dragSource = null;
            };
            button.DragOver += (s, e) =>
            {
                e.Effects = e.Data.GetDataPresent(typeof(TileInfo)) ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
            };
            button.Drop += (s, e) =>
            {
                if (e.Data.GetData(typeof(TileInfo)) is TileInfo source && !ReferenceEquals(source, tile))
                    GroupTiles(source, tile);
                e.Handled = true;
            };
        }
        return button;
    }

    private void GroupTiles(TileInfo source, TileInfo target)
    {
        if (!_commands.Contains(source) || !_commands.Contains(target)) return;
        var destination = _commands.IndexOf(target);
        _commands.Remove(source);
        if (target.IsFolder)
        {
            target.Members!.Add(source);
        }
        else
        {
            var folder = new TileInfo
            {
                Id = "folder-" + ++_folderSequence,
                Label = "Command folder",
                Icon = "▦",
                Size = "standard",
                Color = "#375A72",
                Members = [target, source],
                Hint = "2 commands"
            };
            _commands[_commands.IndexOf(target)] = folder;
        }
        RenderRibbon();
        StatusText.Text = "Tile folder created · click it to open";
    }

    private void RibbonBlank_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(TileInfo)) is TileInfo tile && _commands.Remove(tile))
        {
            _commands.Add(tile);
            RenderRibbon();
            StatusText.Text = "Command moved to end of ribbon";
        }
        e.Handled = true;
    }

    private void ExecuteTile(TileInfo tile)
    {
        if (tile.IsFolder)
        {
            FolderTitle.Text = tile.Label.ToUpperInvariant();
            FolderChildren.Children.Clear();
            foreach (var member in tile.Members!) FolderChildren.Children.Add(CreateTile(member, false, true));
            FolderOverlay.Visibility = Visibility.Visible;
            return;
        }
        switch (tile.Id)
        {
            case "new": Navigate("Receipts"); RequestClearReceipt(); break;
            case "clear": RequestClearReceipt(); break;
            case "find": Navigate("Receipts"); ClientInput.Focus(); break;
            case "deposits": Navigate("Deposits"); break;
            case "prepare-deposit": OpenDepositBuilder_Click(this, new RoutedEventArgs()); break;
            case "daily-binder": OpenIndependentBinder(false); break;
            case "binder-history": OpenIndependentBinder(true); break;
            case "approvals": Navigate("Approvals"); break;
            case "tenders": Navigate("Receipts"); MethodInput.Focus(); break;
            case "print":
            case "reprint": StatusText.Text = "Printing is not connected in the UI prototype"; break;
            default: StatusText.Text = tile.Label + " · demonstration command"; break;
        }
        if (FolderOverlay.Visibility == Visibility.Visible) FolderOverlay.Visibility = Visibility.Collapsed;
    }
    private void OpenIndependentBinder(bool history)
    {
        if (_postingBusy || _pendingPosting is not null || _draftTransition || !RequireConnector("Binder")) return;
        try { IndependentBinderWindow.Show(this, history); }
        catch (Exception ex) { MessageBox.Show(this, "Binder unavailable: " + ex.Message, "TickX", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void CloseFolder_Click(object sender, RoutedEventArgs e) => FolderOverlay.Visibility = Visibility.Collapsed;

    private void RevealLiveTiles()
    {
        _liveRevealed = !_liveRevealed;
        foreach (var shade in _liveBackFaces)
        {
            if (shade.RenderTransform is not TranslateTransform transform) continue;
            var animation = new DoubleAnimation
            {
                To = _liveRevealed ? 0 : 120,
                Duration = TimeSpan.FromMilliseconds(290),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            transform.BeginAnimation(TranslateTransform.YProperty, animation);
        }
    }

    private void RenderNavigation()
    {
        NavigationStack.Children.Clear();
        foreach (var (name, icon, detail, color) in _workspaces)
        {
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(43) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.Children.Add(new TextBlock
            {
                Text = icon,
                Foreground = MakeBrush("#D2E4F3"),
                FontSize = 23,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (!_navCompact)
            {
                var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labels.Children.Add(new TextBlock { Text = name, FontSize = 12, FontWeight = FontWeights.SemiBold });
                labels.Children.Add(new TextBlock { Text = detail, FontSize = 10, Foreground = MakeBrush("#9CADBE") });
                Grid.SetColumn(labels, 1);
                body.Children.Add(labels);
            }
            var button = new Button
            {
                Content = body,
                Background = MakeBrush(color),
                Style = (Style)FindResource("PlainButton"),
                Width = _navCompact ? 56 : 118,
                Height = 56,
                Padding = new Thickness(2),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 6),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ToolTip = name
            };
            var target = name;
            button.Click += (_, _) => Navigate(target);
            NavigationStack.Children.Add(button);
        }
    }
    private void CollapseNav_Click(object sender, RoutedEventArgs e)
    {
        _navCompact = !_navCompact;
        NavColumn.Width = new GridLength(_navCompact ? 72 : 136);
        CollapseNavButton.Content = _navCompact ? "▶" : "◀  WORKSPACES";
        CollapseNavButton.HorizontalContentAlignment = _navCompact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        RenderNavigation();
        StatusText.Text = _navCompact ? "Workspace rail collapsed to icon tiles" : "Workspace rail expanded";
    }
    private void Navigate(string name)
    {
        var isReceipt = name.Equals("Receipts", StringComparison.OrdinalIgnoreCase);
        ReceiptWorkspace.Visibility = isReceipt ? Visibility.Visible : Visibility.Collapsed;
        OtherWorkspace.Visibility = isReceipt ? Visibility.Collapsed : Visibility.Visible;
        WorkspaceHeading.Text = isReceipt ? "Receipt entry" : name;
        WorkspaceSubheading.Text = isReceipt ? "Live Clio directory via NeoLaw API  ·  test posting only" : "Workspace shell · not connected to the accounting engine";
        OtherTitle.Text = name;
        StatusText.Text = name + " workspace opened";
    }
    private void ClearForm()
    {
        ClearValidation();
        RefreshReceiptDate();
        AllocationListPopup.IsOpen = false; InstrumentListPopup.IsOpen = false;
        _clientSearch?.Cancel(); _matterSearch?.Cancel();
        _settingSelection = true;
        _selectedClientId = null; _selectedMatterId = null;
        ClientPopup.IsOpen = false; MatterPopup.IsOpen = false;
        ContactAddressText.Text = "Select a client";
        ContactPhoneText.Text = "";
        ClientInput.Clear(); MatterInput.Clear(); AttorneyInput.SelectedIndex = -1;
        _settingSelection = false;
        AmountInput.Clear();
        MethodInput.SelectedIndex = -1;
        ReferenceInput.Clear();
        SetPayer("");
        MemoInput.Clear();
        TrustRadio.IsChecked = true;
        _tenders.Clear();
        StatusText.Text = "Draft cleared locally · no transaction posted";
        _allocations.Clear();
        AllocationAmountInput.Clear();
        AllocationPurposeInput.Clear();
        UpdateAllocationSummary();
        AllocationEditorToggle.IsChecked = false;
        AllocationListHandle.IsChecked = false;
        InstrumentListHandle.IsChecked = false;
    }

    private void AddAllocation_Click(
        object sender, RoutedEventArgs e)
    {
        if (!_selectedClientId.HasValue)
        {
            ShowValidationError(ClientInput, "Client required", "Select a client from the search results before adding an entry.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(MatterInput.Text)
            && !_selectedMatterId.HasValue)
        {
            ShowValidationError(MatterInput, "Matter selection required", "Choose a matter from the suggestions, or clear Matter for a client-only allocation.");
            return;
        }

        if (AttorneyInput.SelectedItem is not AttorneyHit attorney)
        {
            ShowValidationError(AttorneyInput, "Attorney required", "Select an active attorney for this allocation. If the list is unavailable, restart the connector and reopen POS.");
            AttorneyInput.Focus();
            return;
        }

        if (!decimal.TryParse(
                AllocationAmountInput.Text,
                NumberStyles.Currency,
                CultureInfo.CurrentCulture,
                out decimal amount)
            || amount <= 0
            || decimal.Round(amount, 2) != amount)
        {
            ShowValidationError(AllocationAmountInput, "Invalid allocation amount", "Enter a positive dollar amount with no more than two decimal places.");
            return;
        }

        string purpose = AllocationPurposeInput.Text.Trim();

        if (string.IsNullOrWhiteSpace(purpose))
        {
            ShowValidationError(AllocationPurposeInput, "Purpose required", "Enter what the payment is for before adding this allocation.");
            AllocationPurposeInput.Focus();
            return;
        }

        if (TrustRadio.IsChecked != true &&
            OperatingRadio.IsChecked != true)
        {
            ShowValidationError(TrustRadio, "Destination account required", "Select Trust or Operating before adding this allocation.");
            return;
        }

        ClearValidation();
        _allocations.Add(new ReceiptAllocationDraft
        {
            ClientId = _selectedClientId.Value,
            AttorneyId = attorney.Id,
            AttorneyInitials = attorney.Initials,
            MatterId = _selectedMatterId,
            MatterDisplay = _selectedMatterId.HasValue
                ? MatterInput.Text
                : "Client account — no matter",
            Purpose = purpose,
            Amount = amount,
            Account = TrustRadio.IsChecked == true
                ? "Trust"
                : "Operating"
        });

        ResetAllocationEditor();
        UpdateAllocationSummary();
        MatterInput.Focus();
    }

    private void ResetAllocationEditor()
    {
        _matterSearch?.Cancel();
        _settingSelection = true;
        MatterInput.Clear();
        _selectedMatterId = null;
        _settingSelection = false;
        MatterPopup.IsOpen = false;
        AllocationAmountInput.Clear();
        AllocationPurposeInput.Clear();
        AllocationEditorToggle.IsChecked = false;
    }

    private void RestorePreviousAllocation()
    {
        if (_allocations.Count == 0) return;
        var row = _allocations[^1];
        _allocations.RemoveAt(_allocations.Count - 1);
        _matterSearch?.Cancel();
        _settingSelection = true;
        _selectedMatterId = row.MatterId;
        MatterInput.Text = row.MatterId.HasValue ? row.MatterDisplay : "";
        _settingSelection = false;
        MatterPopup.IsOpen = false;
        AttorneyInput.SelectedItem = _attorneys.FirstOrDefault(a => a.Id == row.AttorneyId);
        TrustRadio.IsChecked = row.Account == "Trust";
        OperatingRadio.IsChecked = row.Account == "Operating";
        AllocationPurposeInput.Text = row.Purpose;
        AllocationAmountInput.Clear();
        AllocationEditorToggle.IsChecked = false;
        UpdateAllocationSummary();
    }

    private void ClearReceipt_Click(object sender, RoutedEventArgs e)
    {
        RequestClearReceipt();
    }

    private async void RequestClearReceipt()
    {
        if (!_postingInitialized || _postingBusy || _pendingPosting is not null || _draftTransition) return;
        if ((_draftKey.HasValue || _selectedClientId.HasValue) && !RequireConnector("Clear receipt")) return;
        if (_selectedClientId.HasValue || _allocations.Count > 0 || _tenders.Count > 0 || HasTenderInput || HasAllocationInput || !string.IsNullOrWhiteSpace(MemoInput.Text))
        {
            if (!ShowMetroMessage("Clear Receipt", "Discard this draft and all of its entries? A saved draft will be retained as discarded, not posted.", true))
                return;
        }

        if (_draftTransition) return;
        _draftTransition = true;
        IsEnabled = false;
        try
        {
            if (_draftKey.HasValue || _selectedClientId.HasValue)
                await SaveDraftAsync("discarded");
            _lastConfirmedReceiptNumber = null;
            ResetDraftIdentity();
            ClearForm();
        }
        catch (Exception ex)
        {
            ReportDraftFailure(ex);
            ShowMetroMessage("Draft not cleared", "The draft could not be marked discarded. Your entries have been retained. Check the connector and retry Clear.");
        }
        finally { IsEnabled = true; _draftTransition = false; RefreshPostingControls(); ClientInput.Focus(); }
    }

    private void UpdateAllocationSummary()
    {
        _visibleTender = ReadVisibleTender();
        _effectiveTenders = _tenders.ToList();
        if (_visibleTender is not null) _effectiveTenders.Add(_visibleTender);
        decimal remaining = TotalReceived - _allocations.Sum(a => a.Amount);
        _visibleAllocation = ReadVisibleAllocation(remaining);
        _effectiveAllocations = _allocations.ToList();
        if (_visibleAllocation is not null) _effectiveAllocations.Add(_visibleAllocation);

        TenderList.ItemsSource = _effectiveTenders;
        AllocationList.ItemsSource = _effectiveAllocations;
        ReceiptTotalText.Text = TotalReceived.ToString("C2");
        AllocatedTotalText.Text = TotalAllocated.ToString("C2");
        AllocationsFooterText.Text = $"Allocated: {TotalAllocated:C2}";
        InstrumentsFooterText.Text = $"Received: {TotalReceived:C2}";
        ClientInput.IsReadOnly = _selectedClientId.HasValue;
        if (ClientInput.IsReadOnly) ClientPopup.IsOpen = false;
        UpdateListHandles();
        RefreshDraftState();

        var error = ValidateReceiptDraft();
        bool empty = !HasTenderInput && !HasAllocationInput && _allocations.Count == 0 && _tenders.Count == 0;
        ReceiptBalanceText.Text = empty ? "No payments entered" : error is null ? "Balanced" :
            ReceiptDifference < 0 ? $"{-ReceiptDifference:C2} required" :
            ReceiptDifference > 0 ? $"{ReceiptDifference:C2} unallocated" : "Entry incomplete";
        ReceiptBalanceText.Foreground = MakeBrush(error is null ? "#83D9A6" : "#E6CAA0");
        if (ValidationPanel.Visibility != Visibility.Visible)
            StatusText.Text = empty ? (_lastConfirmedReceiptNumber.HasValue ? $"Test receipt {_lastConfirmedReceiptNumber:000000} posted · printing not connected" : "Ready for receipt entry.") : error ?? (_postingReady ? "Balanced · Test posting available" : "Balanced · Test posting unavailable");
        RefreshPostingControls();
    }

    // Local validation uses the effective rows; the server independently reconstructs
    // the authoritative receipt from the exact confirmed draft snapshot.
    private string? ValidateReceiptDraft()
    {
        if (!_selectedClientId.HasValue) return "Select a client from the search results.";
        if (HasTenderInput && _visibleTender is null)
            return "Complete the payment method, positive amount and required reference.";
        if (_tenders.Count > 0 && !HasTenderInput)
            return "Enter the additional payment or use Back to restore the previous instrument.";
        if (_effectiveTenders.Count == 0) return "Enter a payment instrument.";
        if (_allocations.Count > 0 && !HasAllocationInput)
            return "Enter the next allocation or restore the previous allocation.";
        if (_visibleAllocation is null)
        {
            if (TotalReceived <= _allocations.Sum(a => a.Amount) && _allocations.Count > 0)
                return "No funds remain for the visible allocation. Adjust the earlier allocations or payments.";
            return "Select an attorney and account, enter a purpose, and choose a valid matter or leave it blank.";
        }
        if (_effectiveAllocations.Any(a => a.ClientId != _selectedClientId.Value ||
            !a.AttorneyId.HasValue || !_attorneys.Any(t => t.Id == a.AttorneyId) ||
            (a.Account != "Trust" && a.Account != "Operating") ||
            string.IsNullOrWhiteSpace(a.Purpose) || a.Amount <= 0m || decimal.Round(a.Amount, 2) != a.Amount))
            return "Correct the invalid allocation before posting.";
        if (_effectiveTenders.Any(t => t.Amount <= 0m || decimal.Round(t.Amount, 2) != t.Amount ||
            string.IsNullOrWhiteSpace(t.Method) || (t.Method != "Cash" && string.IsNullOrWhiteSpace(t.Reference))))
            return "Correct the invalid payment instrument before posting.";
        if (_effectiveAllocations.Select(a => a.Account).Distinct().Count() > 1)
            return "Mixed destination accounts are not supported. Allocate mixed funds to Trust and disburse separately.";
        if (ReceiptDifference != 0m) return "Received and allocated amounts must match.";
        return null;
    }

    private void AddInstrument_Click(
    object sender, RoutedEventArgs e)
    {
        if (_tenders.Count > 0 && !HasTenderInput)
        {
            RestorePreviousInstrument();
            return;
        }
        if (!_selectedClientId.HasValue)
        {
            ShowValidationError(ClientInput, "Client required", "Select a client from the search results before adding an entry.");
            ClientInput.Focus();
            return;
        }

        if (MethodInput.SelectedItem is not ComboBoxItem item
            || item.Content is not string method)
        {
            ShowValidationError(MethodInput, "Payment method required", "Select a method from the list before adding the instrument.");
            MethodInput.Focus();
            return;
        }

        if (!decimal.TryParse(
                AmountInput.Text,
                NumberStyles.Currency,
                CultureInfo.CurrentCulture,
                out decimal amount)
            || amount <= 0
            || decimal.Round(amount, 2) != amount)
        {
            ShowValidationError(AmountInput, "Invalid payment amount", "Enter a positive dollar amount with no more than two decimal places.");
            AmountInput.Focus();
            return;
        }

        string reference = ReferenceInput.Text.Trim();

        if (method != "Cash" &&
            string.IsNullOrWhiteSpace(reference))
        {
            ShowValidationError(ReferenceInput, "Payment reference required", $"Enter the check number, authorization or transaction reference for {method}.");

            ReferenceInput.Focus();
            return;
        }

        ClearValidation();
        _tenders.Add(new PaymentInstrumentDraft
        {
            Method = method,
            Amount = amount,
            Reference = reference,
            PayerName = CurrentPayerName,
            IsThirdPartyPayer = _thirdPartyName.Length > 0
        });

        MethodInput.SelectedIndex = -1;
        AmountInput.Clear();
        ReferenceInput.Clear();
        SetPayer("");

        UpdateAllocationSummary();

        MethodInput.Focus();
    }
    private void RestorePreviousInstrument()
    {
        if (_tenders.Count == 0) return;
        var row = _tenders[^1];
        _tenders.RemoveAt(_tenders.Count - 1);
        MethodInput.SelectedItem = MethodInput.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => Equals(i.Content, row.Method));
        AmountInput.Text = row.Amount.ToString("C2", CultureInfo.CurrentCulture);
        ReferenceInput.Text = row.Reference;
        SetPayer(row.IsThirdPartyPayer ? row.PayerName : "");
        UpdateAllocationSummary();
    }

    private async void ClientInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_settingSelection) return;
        ContactAddressText.Text = "Select a client";
        ContactPhoneText.Text = "";
        _selectedClientId = null; _selectedMatterId = null; AttorneyInput.SelectedIndex = -1;
        _matterSearch?.Cancel();
        MatterPopup.IsOpen = false;
        _settingSelection = true;
        MatterInput.Clear();
        _settingSelection = false;
        _clientSearch?.Cancel();
        var query = ClientInput.Text.Trim();
        if (query.Length < 2) { ClientPopup.IsOpen = false; return; }
        if (!RequireConnector("Client lookup", false)) { ClientPopup.IsOpen = false; return; }
        var cts = _clientSearch = new CancellationTokenSource();
        try
        {
            await Task.Delay(280, cts.Token);
            var url = "/directory/contacts?q=" + Uri.EscapeDataString(query);
            var hits = await DirectoryHttp.GetFromJsonAsync<List<ClientHit>>(url, cts.Token) ?? [];
            if (cts.IsCancellationRequested) return;
            ClientResults.ItemsSource = hits;
            ClientPopup.IsOpen = hits.Count > 0;
            StatusText.Text = hits.Count == 0 ? "No matching Clio contacts" :
                $"{hits.Count} contact suggestion(s) · select an exact client";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            ClientPopup.IsOpen = false;
            StatusText.Text = "NeoLaw directory unavailable · start ClioConnector and verify /directory/health";
        }
        finally
        {
            if (_clientSearch == cts)
                _clientSearch = null;

            cts.Dispose();
        }
    }

    private void ClientResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ClientResults.SelectedItem is not null) SelectClient();
    }
    private void ClientResults_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SelectClient(); e.Handled = true; }
    }
    private async void SelectClient()
    {
        if (_postingBusy || _pendingPosting is not null || ClientInput.IsReadOnly || ClientResults.SelectedItem is not ClientHit hit) return;
        _clientSearch?.Cancel();
        _settingSelection = true;
        _lastConfirmedReceiptNumber = null;
        _selectedClientId = hit.Id;
        _selectedMatterId = null;
        ClientInput.IsReadOnly = true;
        ClientInput.Text = hit.Name; MatterInput.Clear(); AttorneyInput.SelectedIndex = -1;
        _settingSelection = false;
        ClientPopup.IsOpen = false;
        QueueDraftRefresh();
        _ = AutosaveDraftAsync();

        // Populate matters immediately after selecting a contact; no typing required.
        MatterInput.Focus();

        await LoadContactSummaryAsync(hit.Id);

        if (_selectedClientId != hit.Id || _postingBusy || _pendingPosting is not null)
            return;

        await LoadMattersAsync(string.Empty);
    }

    private async Task LoadMattersAsync(string query)
    {
        _matterSearch?.Cancel();
        MatterPopup.IsOpen = false;
        MatterResults.ItemsSource = null;
        if (!_selectedClientId.HasValue) return;
        if (!RequireConnector("Matter lookup", false)) return;

        var cts = _matterSearch = new CancellationTokenSource();
        try
        {
            string url = $"/directory/matters?clientId={_selectedClientId.Value}&q=" +
                         Uri.EscapeDataString(query);
            using var response = await DirectoryHttp.GetAsync(url, cts.Token);
            if (cts.IsCancellationRequested || _matterSearch != cts) return;
            if (!response.IsSuccessStatusCode)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"NeoLaw matter search HTTP {(int)response.StatusCode}: {response.ReasonPhrase}");
                StatusText.Text = $"Matter lookup HTTP {(int)response.StatusCode}; see connector Debug Output";
                return;
            }

            var hits = await response.Content.ReadFromJsonAsync<List<MatterHit>>(
                cancellationToken: cts.Token) ?? [];
            if (cts.IsCancellationRequested || _matterSearch != cts) return;
            MatterResults.ItemsSource = hits;
            MatterPopup.IsOpen = hits.Count > 0;
            StatusText.Text = hits.Count == 0
                ? "No linked matters found. Matter is optional; New Matter will be added later."
                : $"{hits.Count} linked matter(s) — choose one, or leave Matter blank.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            MatterPopup.IsOpen = false;
            System.Diagnostics.Debug.WriteLine("NeoLaw matter lookup: " + ex);
            StatusText.Text = "Matter lookup error: " + ex.GetType().Name + " (see Debug Output)";
        }
        finally
        {
            if (_matterSearch == cts) _matterSearch = null;
            cts.Dispose();
        }
    }

    private async Task LoadAttorneysAsync()
    {
        try
        {
            _attorneys = await DirectoryHttp
                .GetFromJsonAsync<List<AttorneyHit>>(
                    "/directory/attorneys") ?? [];

            AttorneyInput.ItemsSource = _attorneys;
            AttorneyInput.SelectedIndex = -1;
            AttorneyInput.IsEnabled = _attorneys.Count > 0;

            if (_attorneys.Count == 0)
            {
                StatusText.Text =
                    "No active attorneys found.";
            }
        }
        catch (Exception ex)
        {
            _attorneys = [];
            AttorneyInput.ItemsSource = null;
            AttorneyInput.IsEnabled = false;

            System.Diagnostics.Debug.WriteLine(
                "NeoLaw attorney lookup: " + ex);

            StatusText.Text =
                "Attorney directory unavailable.";
        }
    }

    private void SelectAttorneyForMatter(MatterHit matter)
    {
        AttorneyInput.SelectedIndex = -1;

        if (!matter.ResponsibleAttorneyId.HasValue)
            return;

        var attorney = _attorneys.FirstOrDefault(a =>
            a.ClioUserId == matter.ResponsibleAttorneyId);

        if (attorney is not null)
            AttorneyInput.SelectedItem = attorney;
    }

    private async void MatterInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_settingSelection || !_selectedClientId.HasValue) return;
        _selectedMatterId = null;
        AttorneyInput.SelectedIndex = -1;
        // Loading is cancellable; latest search wins.
        await LoadMattersAsync(MatterInput.Text.Trim());
    }

    private async void MatterDropDown_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireConnector("Matter lookup")) return;
        if (!_selectedClientId.HasValue)
        {
            StatusText.Text = "Select a client before choosing a matter.";
            return;
        }
        _settingSelection = true;
        MatterInput.Clear(); AttorneyInput.SelectedIndex = -1;
        _settingSelection = false;
        _selectedMatterId = null;
        MatterInput.Focus();
        await LoadMattersAsync(string.Empty);
    }

    private void MatterResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MatterResults.SelectedItem is not null) SelectMatter();
    }
    private void MatterResults_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SelectMatter(); e.Handled = true; }
    }
    private void SelectMatter()
    {
        if (_postingBusy || _pendingPosting is not null || MatterResults.SelectedItem is not MatterHit hit)
            return;

        _matterSearch?.Cancel();

        _settingSelection = true;

        _selectedMatterId = hit.Id;
        MatterInput.Text = hit.Display;

        _settingSelection = false;
        MatterPopup.IsOpen = false;

        SelectAttorneyForMatter(hit);
        QueueDraftRefresh();

        AttorneyInput.Focus();

        if (AttorneyInput.SelectedItem is AttorneyHit attorney)
        {
            StatusText.Text =
                $"Matter selected · Attorney: {attorney.Initials}";
        }
        else
        {
            StatusText.Text =
                "Matter selected · Assign an attorney manually.";
        }
    }

    private void Receipts_Click(object sender, RoutedEventArgs e) => Navigate("Receipts");
    private void Deposits_Click(object sender, RoutedEventArgs e) => Navigate("Deposits");
    private void Approvals_Click(object sender, RoutedEventArgs e) => Navigate("Approvals");
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        _skipRibbonClick = false;
        if (e.Key == Key.Escape)
        {
            if (FolderOverlay.Visibility == Visibility.Visible) FolderOverlay.Visibility = Visibility.Collapsed;
            else if (!_ribbonPinned) ShowRibbon(false);
            e.Handled = true;
        }
        if (e.Key == Key.F2)
        {
            Navigate("Receipts"); ClientInput.Focus(); e.Handled = true;
        }
    }


    private void RemoveAllocationRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not ReceiptAllocationDraft row) return;
        if (row.IsEditorRow)
        {
            ResetAllocationEditor();
            RestorePreviousAllocation();
        }
        else if (!_allocations.Remove(row))
        {
            return;
        }

        // If only a stored allocation remains and the editor is empty,
        // move it back into the form. The visible allocation receives all
        // remaining funds, so its old split amount must not be retained.
        if (_allocations.Count == 1 && !HasAllocationInput)
            RestorePreviousAllocation();

        UpdateAllocationSummary();
    }

    private void RemoveInstrumentRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not PaymentInstrumentDraft row) return;
        if (row.IsEditorRow)
        {
            MethodInput.SelectedIndex = -1;
            AmountInput.Clear();
            ReferenceInput.Clear();
            SetPayer("");
            RestorePreviousInstrument();
        }
        else if (!_tenders.Remove(row))
        {
            return;
        }

        if (_tenders.Count == 1 && !HasTenderInput)
            RestorePreviousInstrument();

        UpdateAllocationSummary();
    }

    private async Task LoadContactSummaryAsync(long clientId)
    {
        ContactAddressText.Text = "Loading contact details...";
        ContactPhoneText.Text = "";

        try
        {
            var summary =
                await DirectoryHttp.GetFromJsonAsync<ContactSummary>(
                    $"/directory/contacts/{clientId}/summary");

            // Do not display a stale response if the client
            // has changed while the request was running.
            if (_selectedClientId != clientId)
                return;

            ContactAddressText.Text =
                string.IsNullOrWhiteSpace(summary?.Address)
                    ? "No address on file"
                    : summary.Address;

            ContactPhoneText.Text =
                string.IsNullOrWhiteSpace(summary?.Phone)
                    ? "No telephone on file"
                    : summary.Phone;
        }
        catch (Exception ex)
        {
            if (_selectedClientId != clientId)
                return;

            System.Diagnostics.Debug.WriteLine(
                $"Contact summary: {ex.GetType().Name}");

            ContactAddressText.Text =
                "Contact details unavailable";

            ContactPhoneText.Text = "";
        }
    }


    // Drafts are non-posting snapshots; never use the draft number as a receipt number.
    private readonly DispatcherTimer _draftTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly SemaphoreSlim _draftGate = new(1, 1);
    private Guid? _draftKey;
    private long? _draftNumber;
    private string? _lastSavedJson;
    private DateTimeOffset? _lastSavedAt;
    private bool _saveFailed, _savingDraft;
    private string? _draftOperationError;

    private readonly DispatcherTimer _healthTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly CancellationTokenSource _healthLifetime = new();
    private bool _healthBusy, _serviceReady;
    private DateTimeOffset _nextSaveRetry = DateTimeOffset.MinValue;
    private sealed record HealthCheck(string Name, string Status, long? DurationMs, string Code);
    private sealed record HealthReport(int SchemaVersion, string Service, string Status, DateTimeOffset ObservedAt, List<HealthCheck>? Checks);

    private async Task PollHealthAsync()
    {
        if (_healthBusy || _healthLifetime.IsCancellationRequested) return;
        _healthBusy = true;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(_healthLifetime.Token);
        budget.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var response = await ConnectorHealthHttp.GetAsync("/health/ready", budget.Token);
            if (_healthLifetime.IsCancellationRequested) return;
            if (response.StatusCode != System.Net.HttpStatusCode.OK && response.StatusCode != System.Net.HttpStatusCode.ServiceUnavailable)
            {
                SetHealth("Health unknown", "#E6CAA0", $"Readiness endpoint returned HTTP {(int)response.StatusCode}.");
                return;
            }
            var report = await response.Content.ReadFromJsonAsync<HealthReport>(cancellationToken: budget.Token);
            if (_healthLifetime.IsCancellationRequested) return;
            if (report is null || report.SchemaVersion != 1 || report.Service != "clio-connector" || report.Checks is null)
            {
                SetHealth("Health unknown", "#E6CAA0", "Unexpected health contract.");
                return;
            }
            string detail = string.Join("\n", report.Checks.Select(c => $"{c.Name}: {c.Status} ({c.Code})"));
            bool ready = response.IsSuccessStatusCode && report.Status == "ready";
            SetHealth(ready ? "Connected" : "Service degraded", ready ? "#83D9A6" : "#EF969B", detail);
        }
        catch (OperationCanceledException) when (_healthLifetime.IsCancellationRequested) { }
        catch (HttpRequestException) { SetHealth("Disconnected", "#EF969B", "Local connector did not respond successfully."); }
        catch (OperationCanceledException) { SetHealth("Health timeout", "#EF969B", "Local readiness check exceeded its time budget."); }
        catch (Exception) { SetHealth("Health unknown", "#E6CAA0", "Unable to interpret the readiness response."); }
        finally { _healthBusy = false; }
    }

    private void SetHealth(string label, string color, string detail)
    {
        bool wasReady = _serviceReady;
        _serviceReady = label == "Connected";
        if (_serviceReady && !wasReady)
            _nextSaveRetry = DateTimeOffset.MinValue;
        HealthStatusText.Text = label;
        HealthStatusText.Foreground = HealthDot.Fill = MakeBrush(color);
        HealthIndicator.ToolTip = detail + $"\nLast checked: {DateTime.Now:T}";
        RefreshDraftState();
    }

    // A cached readiness check is a UI convenience, not authorization.
    // Protected requests still validate the session and handle transport failures.
    private bool RequireConnector(string operation, bool showDialog = true)
    {
        if (_serviceReady && !_healthLifetime.IsCancellationRequested) return true;
        const string message = "NeoLaw services are unavailable. Restore the connector and wait for Connected, then retry. Existing work has been retained.";
        StatusText.Text = operation + " unavailable · connector not ready";
        if (showDialog) ShowMetroMessage(operation, message);
        return false;
    }

    private void RefreshDraftState()
    {
        RefreshPostingControls();
        if (_postingBusy || _pendingPosting is not null || !_selectedClientId.HasValue) return;
        string prefix = _draftNumber.HasValue ? $"D-{_draftNumber:000000}" : "NEW DRAFT";
        bool dirty = _saveFailed || !_draftNumber.HasValue || System.Text.Json.JsonSerializer.SerializeToElement(CaptureDraft(), DraftJson).GetRawText() != _lastSavedJson;
        bool unsaved = dirty && (_saveFailed || !_serviceReady);
        string state = _draftOperationError is not null ? _draftOperationError : unsaved ? "UNSAVED" : _savingDraft ? "Saving…" : dirty ? "Unsaved changes" : "Saved";
        DraftNumberText.Text = prefix + " · " + state;
        DraftNumberText.Foreground = MakeBrush(_draftOperationError is not null || unsaved ? "#EF969B" : _savingDraft || dirty ? "#E6CAA0" : "#83D9A6");
        string saved = _lastSavedAt.HasValue ? $"Last saved {_lastSavedAt.Value.ToLocalTime():g}. " : "No confirmed save yet. ";
        DraftNumberText.ToolTip = (_draftOperationError is not null ? "Discard not confirmed. Restore connectivity and retry Clear. Autosave paused. " : "") + saved + (dirty ? "Latest changes are not confirmed in PostgreSQL. " : "Current snapshot confirmed. ") + "Not posted.";
    }

    private bool _draftTransition, _allowClose;
    private string _thirdPartyName = "";
    private static string DraftOwner => TickXLogin.DraftScope;
    private string CurrentPayerName => _thirdPartyName.Length > 0 ? _thirdPartyName : ClientInput.Text.Trim();

    private void SetPayer(string name)
    {
        _thirdPartyName = name.Trim();
        PayerButton.Content = new TextBlock
        {
            Text = _thirdPartyName.Length == 0 ? "Payer: Client" : "From: " + _thirdPartyName,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 118
        };
        PayerButton.ToolTip = _thirdPartyName.Length == 0 ? "Change payer for this instrument" : _thirdPartyName;
        QueueDraftRefresh();
    }

    // Shared Metro dialog surface. No native MessageBox styling dependency.
    private TextBlock DialogText(string text, string color = "#E7EDF5") => new()
    {
        Text = text,
        Foreground = MakeBrush(color),
        FontSize = 13,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 8)
    };

    private Window CreateMetroDialog(string title, FrameworkElement content,
        string acceptText, string? cancelText, bool safeDefault, double width = 440)
    {
        var dialog = new Window
        {
            Owner = this,
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            Background = MakeBrush("#101927"),
            Foreground = MakeBrush("#E7EDF5"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13
        };
        var root = new DockPanel();
        var header = new DockPanel { Background = MakeBrush("#162335"), LastChildFill = true };
        var close = new Button { Content = "×", Width = 34, Height = 34, Style = (Style)FindResource("PlainButton"), Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "Close dialog" };
        System.Windows.Automation.AutomationProperties.SetName(close, "Close dialog");
        close.Click += (_, _) => dialog.DialogResult = false;
        DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
        var heading = new TextBlock { Text = title, Foreground = MakeBrush("#90B9D4"), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(14, 8, 8, 8) };
        heading.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) dialog.DragMove(); };
        header.Children.Add(heading); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var body = new StackPanel { Margin = new Thickness(16) }; body.Children.Add(content);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var accept = new Button { Content = acceptText, Style = (Style)FindResource("PlainButton"), Background = MakeBrush(safeDefault ? "#773D45" : "#20566E"), MinWidth = 90, Height = 32, IsDefault = !safeDefault, Padding = new Thickness(12, 3, 12, 3) };
        accept.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(accept);
        Button? cancel = null;
        if (cancelText is not null)
        {
            cancel = new Button { Content = cancelText, Style = (Style)FindResource("PlainButton"), MinWidth = 90, Height = 32, IsCancel = true, IsDefault = safeDefault, Margin = new Thickness(8, 0, 0, 0) };
            buttons.Children.Add(cancel);
        }
        body.Children.Add(buttons); root.Children.Add(body);
        dialog.Content = new Border { BorderBrush = MakeBrush("#476077"), BorderThickness = new Thickness(1), Child = root };
        dialog.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.DialogResult = false; } };
        dialog.Loaded += (_, _) => { if (safeDefault && cancel is not null) cancel.Focus(); else accept.Focus(); };
        return dialog;
    }

    private bool ShowMetroMessage(string title, string message, bool confirm = false)
    {
        var dialog = CreateMetroDialog(title, DialogText(message), confirm ? "Discard" : "OK", confirm ? "Cancel" : null, confirm);
        return dialog.ShowDialog() == true;
    }

    private void Payer_Click(object sender, RoutedEventArgs e)
    {
        if (!_selectedClientId.HasValue)
        {
            ShowValidationError(ClientInput, "Client required", "Select the client whose account will be credited first.");
            return;
        }
        var panel = new StackPanel();
        panel.Children.Add(DialogText("Credited to: " + ClientInput.Text, "#90B9D4"));
        panel.Children.Add(DialogText("Enter the third-party payer’s name, or leave blank if the client paid."));
        var input = new TextBox { Text = _thirdPartyName, MaxLength = 200, Margin = new Thickness(0, 8, 0, 10), Style = (Style)FindResource("Input") };
        panel.Children.Add(input);
        var dialog = CreateMetroDialog("Received from", panel, "Apply", "Cancel", false, 430);
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        if (dialog.ShowDialog() == true) SetPayer(input.Text);
    }

    private sealed record DraftSnapshot(long ClientId, string ClientName, long? MatterId, string MatterText,
        long? AttorneyId, string Account, string Purpose, string AllocationAmount, string Method, string Amount,
        string Reference, string ThirdPartyName, string Memo, List<ReceiptAllocationDraft> Allocations,
        List<PaymentInstrumentDraft> Instruments);
    private sealed record DraftEnvelope(Guid Key, string Owner, string Status, System.Text.Json.JsonElement Snapshot);
    private sealed record SavedDraft(Guid Key, long Number, DateTimeOffset UpdatedAt, DateTimeOffset CreatedAt, System.Text.Json.JsonElement Snapshot);

    private DraftSnapshot CaptureDraft() => new(_selectedClientId!.Value, ClientInput.Text, _selectedMatterId,
        MatterInput.Text, (AttorneyInput.SelectedItem as AttorneyHit)?.Id, TrustRadio.IsChecked == true ? "Trust" : "Operating",
        AllocationPurposeInput.Text, AllocationAmountInput.Text, (MethodInput.SelectedItem as ComboBoxItem)?.Content as string ?? "",
        AmountInput.Text, ReferenceInput.Text, _thirdPartyName, MemoInput.Text, _allocations.ToList(), _tenders.ToList());

    private static readonly System.Text.Json.JsonSerializerOptions DraftJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    private async Task SaveDraftAsync(string status = "in_progress", bool force = false)
    {
        await _draftGate.WaitAsync();
        try
        {
            if (!_selectedClientId.HasValue) return;
            var snapshot = System.Text.Json.JsonSerializer.SerializeToElement(CaptureDraft(), DraftJson);
            var json = snapshot.GetRawText();
            if (!force && status == "in_progress" && !_saveFailed && _draftNumber.HasValue && json == _lastSavedJson) { RefreshDraftState(); return; }
            _draftKey ??= Guid.NewGuid();
            _savingDraft = true;
            _draftOperationError = null;
            RefreshDraftState();
            using var response = await DirectoryHttp.PutAsJsonAsync("/pos/drafts", new DraftEnvelope(_draftKey.Value, DraftOwner, status, snapshot));
            response.EnsureSuccessStatusCode();
            var saved = await response.Content.ReadFromJsonAsync<SavedDraft>() ?? throw new InvalidOperationException("Missing draft response");
            if (saved.Key != _draftKey.Value || saved.Number <= 0 || !JsonElement.DeepEquals(saved.Snapshot, snapshot))
                throw new InvalidOperationException("Draft save response did not match the submitted snapshot.");
            _draftNumber = saved.Number;
            _lastSavedJson = json;
            _lastSavedAt = saved.UpdatedAt;
            _saveFailed = false;
            _nextSaveRetry = DateTimeOffset.MinValue;
        }
        catch
        {
            _saveFailed = true;
            _nextSaveRetry = DateTimeOffset.UtcNow.AddSeconds(15);
            if (status == "discarded") _draftOperationError = "Discard failed";
            throw;
        }
        finally { _savingDraft = false; _draftGate.Release(); RefreshDraftState(); }
    }

    private async Task AutosaveDraftAsync()
    {
        if (!_postingInitialized || _postingBusy || _pendingPosting is not null || _draftTransition || _draftOperationError is not null || !_selectedClientId.HasValue || _draftGate.CurrentCount == 0 || !_serviceReady || DateTimeOffset.UtcNow < _nextSaveRetry) return;
        try { await SaveDraftAsync(); }
        catch (Exception ex) { ReportDraftFailure(ex); }
    }

    private void ReportDraftFailure(Exception ex)
    {
        System.Diagnostics.Debug.WriteLine("Draft save/recovery: " + ex.GetType().Name);
        if (_selectedClientId.HasValue) RefreshDraftState();
        else StatusText.Text = "Draft recovery unavailable. Check connector health and retry Recover.";
    }

    private void ResetDraftIdentity()
    {
        _draftKey = null; _draftNumber = null; _lastSavedJson = null; _lastSavedAt = null;
        _saveFailed = false; _draftOperationError = null; _nextSaveRetry = DateTimeOffset.MinValue;
        DraftNumberText.Foreground = MakeBrush("#E6CAA0");
        DraftNumberText.Text = "NEW DRAFT";
        DraftNumberText.ToolTip = "No official receipt number has been assigned.";
    }

    private async void RecoverDraft_Click(object sender, RoutedEventArgs e)
    {
        if (!_postingInitialized || _postingBusy || _pendingPosting is not null || _draftTransition) return;
        if (_selectedClientId.HasValue || HasTenderInput || HasAllocationInput || !string.IsNullOrWhiteSpace(MemoInput.Text))
        {
            ShowMetroMessage("Recover draft", "Clear the current draft before recovering another one.");
            return;
        }
        if (!RequireConnector("Recover draft")) return;
        await OfferRecoveryAsync(interactive: true);
    }

    private async Task OfferRecoveryAsync(bool interactive = false)
    {
        if (_draftTransition || _selectedClientId.HasValue || HasTenderInput || HasAllocationInput || !string.IsNullOrWhiteSpace(MemoInput.Text)) return;
        if (_attorneys.Count == 0)
        {
            ShowMetroMessage("Recover draft", "The attorney directory must be available before recovering a receipt. Restore the connector and reopen POS.");
            return;
        }
        _draftTransition = true; IsEnabled = false;
        try
        {
            var rows = await DirectoryHttp.GetFromJsonAsync<List<SavedDraft>>("/pos/drafts?owner=" + Uri.EscapeDataString(DraftOwner)) ?? [];
            if (rows.Count == 0) { StatusText.Text = "No incomplete drafts found for the signed-in staff member."; return; }
            var panel = new StackPanel();
            panel.Children.Add(DialogText("Select an incomplete receipt to continue."));
            var list = new ListBox { Background = MakeBrush("#19273B"), Foreground = MakeBrush("#E7EDF5"), BorderBrush = MakeBrush("#344760"), MaxHeight = 220, MinHeight = 90, Margin = new Thickness(0, 4, 0, 0) };
            list.ItemContainerStyle = (Style)FindResource("MetroDialogListItem");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            foreach (var row in rows)
                list.Items.Add(new ListBoxItem { Content = $"D-{row.Number:000000} · {row.UpdatedAt.ToLocalTime():g}", Tag = row });
            list.SelectedIndex = 0; panel.Children.Add(list);
            var picker = CreateMetroDialog("Recover incomplete receipt", panel, "Recover selected draft", "Cancel", false, 470);
            if (picker.ShowDialog() != true || list.SelectedItem is not ListBoxItem chosen || chosen.Tag is not SavedDraft saved) return;
            var data = saved.Snapshot.Deserialize<DraftSnapshot>(DraftJson) ?? throw new InvalidOperationException("Invalid draft snapshot");
            _settingSelection = true;
            try
            {
                _lastConfirmedReceiptNumber = null;
                _selectedClientId = data.ClientId; _selectedMatterId = data.MatterId;
                ClientInput.Text = data.ClientName; MatterInput.Text = data.MatterText;
                AttorneyInput.SelectedItem = _attorneys.FirstOrDefault(a => a.Id == data.AttorneyId);
                TrustRadio.IsChecked = data.Account == "Trust"; OperatingRadio.IsChecked = data.Account == "Operating";
                AllocationPurposeInput.Text = data.Purpose; AllocationAmountInput.Text = data.AllocationAmount;
                MethodInput.SelectedItem = MethodInput.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Content, data.Method));
                AmountInput.Text = data.Amount; ReferenceInput.Text = data.Reference; SetPayer(data.ThirdPartyName); MemoInput.Text = data.Memo;
                _allocations.Clear(); foreach (var a in data.Allocations) _allocations.Add(a);
                _tenders.Clear(); foreach (var t in data.Instruments) _tenders.Add(t);
            }
            finally { _settingSelection = false; }
            _draftKey = saved.Key; _draftNumber = saved.Number;
            _lastSavedJson = System.Text.Json.JsonSerializer.SerializeToElement(data, DraftJson).GetRawText();
            _lastSavedAt = saved.UpdatedAt; _saveFailed = false; _draftOperationError = null; _nextSaveRetry = DateTimeOffset.MinValue;
            UpdateAllocationSummary();
            await LoadContactSummaryAsync(data.ClientId);
            if (saved.CreatedAt.ToLocalTime().Date < DateTime.Today)
                ShowMetroMessage("Overnight draft", "This draft was created on an earlier date. Review the payment and allocation before proceeding. It has not been posted.");
        }
        catch (Exception ex)
        {
            ReportDraftFailure(ex);
            if (interactive)
                ShowMetroMessage("Recover draft", "Draft recovery could not be completed. Check the connector and session, then retry. No new receipt has been posted.");
        }
        finally { IsEnabled = true; _draftTransition = false; RefreshPostingControls(); }
    }

    private async void OnDraftWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_allowClose) return;
        if (_postingBusy || _pendingPosting is not null) { e.Cancel = true; return; }
        if (_draftTransition) { e.Cancel = true; return; }
        if (!_selectedClientId.HasValue) return;
        e.Cancel = true;
        if (_draftOperationError is not null)
        {
            ShowMetroMessage("Draft discard unconfirmed", "The previous discard was not confirmed. Restore the connector and retry Clear before closing.");
            return;
        }
        _draftTransition = true; IsEnabled = false;
        try
        {
            await SaveDraftAsync();
            _allowClose = true; _draftTimer.Stop(); Dispatcher.BeginInvoke(new Action(Close));
        }
        catch (Exception ex)
        {
            ReportDraftFailure(ex);
            ShowMetroMessage("Draft not saved", "Your latest draft could not be saved. The window will remain open so you can retry after restoring the connection.");
        }
        finally { IsEnabled = true; _draftTransition = false; }
    }
}
