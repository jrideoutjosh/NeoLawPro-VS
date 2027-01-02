using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

internal static class IndependentBinderWindow
{
    // True only when a new packet was submitted and its terminal outcome was confirmed.
    internal static bool Show(Window owner, bool startHistory)
    {
        using var issuance = new IndependentBinderIssuance();
        if (!issuance.CanPrint) throw new InvalidOperationException("Receipt read, deposit read and deposit print permissions are required.");
        var branding = ReceiptDocumentRenderer.ReadBranding();
        var win = new Window { Owner = owner, Title = startHistory ? "TickX · Binder History · TEST ONLY" : "TickX · Daily Binder · TEST ONLY", Width = 930, Height = 790, MaxWidth = SystemParameters.WorkArea.Width, MaxHeight = SystemParameters.WorkArea.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Brushes.Black };
        var root = new DockPanel(); win.Content = root;
        var top = new StackPanel { Margin = new Thickness(10) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        TextBlock Text(string text, double size = 12, bool bold = false) => new() { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 3) };
        var counts = Text("Loading outstanding receipts…", 14, true); top.Children.Add(counts);
        var mode = new WrapPanel(); top.Children.Add(mode);
        Button Button(Panel parent, string name) { var b = new Button { Content = name, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4) }; parent.Children.Add(b); return b; }
        var newPacket = Button(mode, "Outstanding receipts"); var history = Button(mode, "Binder history");
        newPacket.Visibility = history.Visibility = Visibility.Collapsed;
        var picker = new ComboBox { Width = 460, MaxWidth = 520, DisplayMemberPath = "Label", Margin = new Thickness(0, 0, 6, 4) }; mode.Children.Add(picker);
        var older = Button(mode, "Older 100");
        var actions = new WrapPanel(); top.Children.Add(actions);
        var print = Button(actions, "Print Binder…"); var recover = Button(actions, "Resume interrupted print…"); var refresh = Button(actions, "Refresh"); var close = Button(actions, "Close");
        var status = Text("Preview — not issued."); top.Children.Add(status);
        var lastResult = Text("", 12, true); top.Children.Add(lastResult);
        var viewer = new NeoLaw.SharedUI.PagedDocumentPreview { Zoom = 75 };
        var previewHost = new Grid(); previewHost.Children.Add(viewer); root.Children.Add(previewHost);
        var busyText = new TextBlock { Text = "Preparing preview…", Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var progressPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20) };
        progressPanel.Children.Add(new NeoLaw.SharedUI.MetroProgressRing()); progressPanel.Children.Add(busyText);
        var busyOverlay = new Border { Background = new SolidColorBrush(Color.FromRgb(22, 35, 53)), Child = progressPanel, Visibility = Visibility.Collapsed };
        var emptyText = new TextBlock { Foreground = Brushes.White, FontSize = 15, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420, Margin = new Thickness(20), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var emptyOverlay = new Border { Background = new SolidColorBrush(Color.FromRgb(22, 35, 53)), Child = emptyText, Visibility = Visibility.Collapsed };
        previewHost.Children.Add(emptyOverlay);
        previewHost.Children.Add(busyOverlay);
        FinancialCorrections.BlockViewerPrinting(win);
        void Rendering(int n, int total) => busyText.Text = $"Preparing worksheets… {n} of {total}";
        bool busy = false, historyMode = startHistory, suppress = false, completed = false;
        long? historyBefore = null;
        DailyBinderQueue? queue = null; DailyBinderPreview? preview = null; DailyBinderHistoryItem[] rows = [];
        DailyBinderHistoryItem? Selected() => historyMode ? picker.SelectedItem as DailyBinderHistoryItem : null;
        void Enable()
        {
            var selected = Selected();
            newPacket.IsEnabled = !busy && historyMode; history.IsEnabled = !busy && !historyMode;
            picker.Visibility = older.Visibility = historyMode ? Visibility.Visible : Visibility.Collapsed;
            picker.IsEnabled = !busy; older.IsEnabled = !busy && rows.Length == 100;
            print.Content = historyMode ? "Reprint Binder…" : "Print Binder…";
            print.IsEnabled = !busy && issuance.CanPrint && !issuance.HasPending && !issuance.HasLegacyPending && preview is not null && viewer.Document is not null && queue is not null && (historyMode ? selected is not null && selected.PendingCount == 0 : queue.PendingIssuanceCount == 0);
            recover.Visibility = issuance.HasPending ? Visibility.Visible : Visibility.Collapsed;
            recover.IsEnabled = !busy && issuance.CanPrint && issuance.HasPending;
            refresh.IsEnabled = close.IsEnabled = !busy;
            emptyText.Text = status.Text;
            emptyOverlay.Visibility = !busy && viewer.Document is null ? Visibility.Visible : Visibility.Collapsed;
        }
        void UpdateCounts()
        {
            counts.Text = queue is null ? "Outstanding receipt counts unavailable." : $"{queue.ReadyCount} ready for binder · {queue.WaitingCount} waiting" + (queue.PendingIssuanceCount > 0 ? $" · {queue.PendingIssuanceCount} interrupted print(s)" : "");
        }
        async Task LoadHistory(long? before = null, long? select = null)
        {
            rows = await issuance.History(before); historyBefore = before;
            suppress = true;
            try { picker.ItemsSource = rows; picker.SelectedItem = rows.FirstOrDefault(x => x.PacketId == select) ?? rows.FirstOrDefault(); }
            finally { suppress = false; }
        }
        async Task Check(bool reloadHistory = false)
        {
            var oldPreview = preview; var oldDocument = viewer.Document;
            preview = null; viewer.Document = null; queue = null; UpdateCounts();
            busyText.Text = "Loading binder…";
            queue = await issuance.Queue(); UpdateCounts();
            if (historyMode && reloadHistory) await LoadHistory(historyBefore, Selected()?.PacketId);
            var selected = Selected();
            if (historyMode && selected is null) { status.Text = "No historical packets on this page."; return; }
            var current = await issuance.Preview(selected?.PacketId);
            if (current is null)
            {
                status.Text = queue.ReadyCount > 0 ? "Ready receipts exist but preview is unavailable. Refresh or contact administrator."
                    : queue.OutstandingCount == 0 ? "All caught up. No outstanding receipts."
                    : "No receipts ready to print. Review waiting receipts before preparing the next binder.";
            }
            else
            {
                if (selected is not null && current.Snapshot.Receipts.Length != selected.ReceiptCount) throw new InvalidDataException("History receipt count mismatch.");
                if (selected is null && !current.Snapshot.Receipts.Select(x => x.ReceiptId).OrderBy(x => x).SequenceEqual(queue.Items.Where(x => x.QueueStatus == "ready").Select(x => x.ReceiptId).OrderBy(x => x))) throw new InvalidDataException("Outstanding membership changed during preview. Refresh and review.");
                // A fresh hash and packet identity permit reuse of the already reviewed preview.
                viewer.Document = oldDocument is not null && oldPreview is not null && oldPreview.PacketId == current.PacketId && oldPreview.SnapshotHash == current.SnapshotHash
                    ? oldDocument : await IndependentBinderRenderer.BuildAsync(current.Snapshot, branding, selected?.CreatedAt ?? current.ObservedAt, current.PacketId, progress: Rendering);
                preview = current;
                status.Text = selected is null ? $"Ready to print — {current.Snapshot.Receipts.Length} receipts." : $"BP-{selected.PacketId:000000} · {selected.ReceiptCount} receipts · {selected.IssuanceCount} prior issuance(s) · Latest: {selected.LatestOutcome.Replace('_', ' ')}. Original snapshot only; later corrections not included.";
            }
            if (queue.WaitingCount > 0) status.Text += " Waiting receipts remain outstanding: " + string.Join(", ", queue.Items.Where(x => x.QueueStatus != "ready").Take(8).Select(x => $"{x.ReceiptNumber:000000} ({x.QueueStatus.Replace('_', ' ')})")) + (queue.WaitingCount > 8 ? " …" : ".");
            if (queue.PendingIssuanceCount > 0) status.Text += " Resolve pending issuance(s) before new printing. Pending historical packets cannot be reprinted.";
            if (issuance.HasLegacyPending) status.Text += " Recover previous deposit document from Deposit Itemization before printing.";
            if (issuance.HasPending) status.Text += " Local recovery required; do not reprint blindly.";
        }
        async Task Run(Func<Task> action)
        {
            if (busy) return; busy = true; busyText.Text = "Working…"; busyOverlay.Visibility = Visibility.Visible; viewer.IsEnabled = false; Enable();
            try { await action(); }
            catch (Exception ex) { preview = null; viewer.Document = null; queue = null; UpdateCounts(); status.Text = "Operation not confirmed: " + ex.Message + (issuance.HasPending ? " Recovery retained; use Recover issuance." : " Refresh before retrying."); }
            finally
            {
                busyOverlay.Visibility = Visibility.Collapsed; viewer.IsEnabled = true; busy = false;
                if (completed) win.DialogResult = true;
                else Enable();
            }
        }
        newPacket.Click += async (_, _) => await Run(async () => { historyMode = false; await Check(); });
        history.Click += async (_, _) => await Run(async () => { historyMode = true; historyBefore = null; await Check(true); });
        older.Click += async (_, _) => await Run(async () => { if (rows.Length == 100) { await LoadHistory(rows.Min(x => x.PacketId)); await Check(); } });
        picker.SelectionChanged += async (_, _) => { if (!suppress && historyMode) await Run(CheckSelection); };
        Task CheckSelection() => Check();
        refresh.Click += async (_, _) => await Run(() => Check(historyMode));
        recover.Click += async (_, _) => await Run(async () => { lastResult.Text = await issuance.Recover(); await Check(historyMode); });
        print.Click += async (_, _) => await Run(async () =>
        {
            var previous = preview ?? throw new InvalidOperationException("Refresh the packet first.");
            var selected = Selected();
            if (issuance.HasPending || issuance.HasLegacyPending || !issuance.CanPrint) throw new InvalidOperationException("Resolve previous document issuance first.");
            if (MessageBox.Show(win, selected is null ? $"Assign all {previous.Snapshot.Receipts.Length} displayed receipts permanently to a new packet and print? If printing fails, use Binder History or recovery; do not prepare another packet." : $"Reprint BP-{selected.PacketId:000000} ({selected.ReceiptCount} receipts) from its original snapshot? Retain any prior handwritten sheets; this is not a current correction worksheet.", "Confirm binder issuance", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var dialog = new PrintDialog { UserPageRangeEnabled = false, SelectedPagesEnabled = false, CurrentPageEnabled = false };
            if (dialog.ShowDialog() != true) { status.Text = "Printing cancelled; no issuance or membership change."; return; }
            string printer = ControlledDepositIssuance.ValidatePrinter(dialog);
            await Check(historyMode);
            if (preview is null || preview.PacketId != previous.PacketId || preview.SnapshotHash != previous.SnapshotHash) { status.Text = "Packet changed. Review the refreshed preview before printing."; return; }
            if (queue is null || (selected is null ? queue.PendingIssuanceCount > 0 : Selected()?.PendingCount != 0)) { status.Text = "Pending issuance must be resolved before printing."; return; }
            var result = await issuance.Print(preview, printer, async issue =>
            {
                var rendered = await IndependentBinderRenderer.BuildAsync(issue.Snapshot, branding, selected?.CreatedAt ?? issue.IssuedAt, issue.PacketId, issue, Rendering);
                busyText.Text = "Submitting print job…";
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                if (ControlledDepositIssuance.ValidatePrinter(dialog) != printer) throw new InvalidOperationException("Printer changed.");
                return () => { dialog.PrintDocument(rendered.DocumentPaginator, $"NeoLaw TEST BP-{issue.PacketId:000000} ISS-{issue.IssuanceNo:000}"); };
            });
            lastResult.Text = result.Message;
            // No extra network request after confirmed submission of a new packet.
            // Historical reprints remain open; uncertain/failed outcomes remain visible.
            if (!historyMode && result.Submitted) { completed = true; return; }
            await Check(historyMode);
        });
        close.Click += (_, _) => win.Close(); win.Closing += (_, e) => { if (busy) e.Cancel = true; };
        win.Loaded += async (_, _) => await Run(() => Check(historyMode));
        Enable(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(win); return win.ShowDialog() == true && completed;
    }
}
