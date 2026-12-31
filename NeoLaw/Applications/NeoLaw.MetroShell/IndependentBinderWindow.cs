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
    internal static void Show(Window owner, bool startHistory)
    {
        using var issuance = new IndependentBinderIssuance();
        if (!issuance.CanPrint) throw new InvalidOperationException("Receipt read, deposit read and deposit print permissions are required.");
        var branding = ReceiptDocumentRenderer.ReadBranding();
        var win = new Window { Owner = owner, Title = "TickX · Daily Binder · TEST ONLY", Width = 930, Height = 790, MaxWidth = SystemParameters.WorkArea.Width, MaxHeight = SystemParameters.WorkArea.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Brushes.Black };
        var root = new DockPanel(); win.Content = root;
        var top = new StackPanel { Margin = new Thickness(10) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        TextBlock Text(string text, double size = 12, bool bold = false) => new() { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 3) };
        var counts = Text("Loading outstanding receipts…", 14, true); top.Children.Add(counts);
        var mode = new WrapPanel(); top.Children.Add(mode);
        Button Button(Panel parent, string name) { var b = new Button { Content = name, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4) }; parent.Children.Add(b); return b; }
        var newPacket = Button(mode, "Outstanding receipts"); var history = Button(mode, "Binder history");
        var picker = new ComboBox { Width = 460, MaxWidth = 520, DisplayMemberPath = "Label", Margin = new Thickness(0, 0, 6, 4) }; mode.Children.Add(picker);
        var older = Button(mode, "Older 100");
        var actions = new WrapPanel(); top.Children.Add(actions);
        var print = Button(actions, "Issue & print…"); var recover = Button(actions, "Recover issuance…"); var refresh = Button(actions, "Refresh"); var close = Button(actions, "Close");
        var status = Text("Preview — not issued."); top.Children.Add(status);
        var lastResult = Text("", 12, true); top.Children.Add(lastResult);
        var viewer = new DocumentViewer { Zoom = 75 }; root.Children.Add(viewer); FinancialCorrections.BlockViewerPrinting(win);
        bool busy = false, historyMode = startHistory, suppress = false;
        long? historyBefore = null;
        DailyBinderQueue? queue = null; DailyBinderPreview? preview = null; DailyBinderHistoryItem[] rows = [];
        DailyBinderHistoryItem? Selected() => historyMode ? picker.SelectedItem as DailyBinderHistoryItem : null;
        void Enable()
        {
            var selected = Selected();
            newPacket.IsEnabled = !busy && historyMode; history.IsEnabled = !busy && !historyMode;
            picker.Visibility = older.Visibility = historyMode ? Visibility.Visible : Visibility.Collapsed;
            picker.IsEnabled = !busy; older.IsEnabled = !busy && rows.Length == 100;
            print.Content = historyMode ? "Issue & reprint…" : "Issue & print…";
            print.IsEnabled = !busy && issuance.CanPrint && !issuance.HasPending && !issuance.HasLegacyPending && preview is not null && viewer.Document is not null && queue is not null && (historyMode ? selected is not null && selected.PendingCount == 0 : queue.PendingIssuanceCount == 0);
            recover.Visibility = issuance.HasPending ? Visibility.Visible : Visibility.Collapsed;
            recover.IsEnabled = !busy && issuance.CanPrint && issuance.HasPending;
            refresh.IsEnabled = close.IsEnabled = !busy;
        }
        void UpdateCounts()
        {
            counts.Text = queue is null ? "Outstanding receipt counts unavailable." : $"{queue.OutstandingCount} outstanding · {queue.ReadyCount} ready · {queue.WaitingCount} awaiting preparation / review · {queue.PendingIssuanceCount} unresolved server issuance(s)";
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
            preview = null; viewer.Document = null; queue = null; UpdateCounts();
            queue = await issuance.Queue(); UpdateCounts();
            if (historyMode && reloadHistory) await LoadHistory(historyBefore, Selected()?.PacketId);
            var selected = Selected();
            if (historyMode && selected is null) { status.Text = "No historical packets on this page."; return; }
            var current = await issuance.Preview(selected?.PacketId);
            if (current is null)
            {
                status.Text = queue.ReadyCount == 0 ? "No eligible outstanding receipts. Prepare any remaining physical instruments first." : "Ready receipts exist but preview is unavailable. Refresh or contact administrator.";
            }
            else
            {
                if (selected is not null && current.Snapshot.Receipts.Length != selected.ReceiptCount) throw new InvalidDataException("History receipt count mismatch.");
                if (selected is null && !current.Snapshot.Receipts.Select(x => x.ReceiptId).OrderBy(x => x).SequenceEqual(queue.Items.Where(x => x.QueueStatus == "ready").Select(x => x.ReceiptId).OrderBy(x => x))) throw new InvalidDataException("Outstanding membership changed during preview. Refresh and review.");
                viewer.Document = IndependentBinderRenderer.Build(current.Snapshot, branding, selected?.CreatedAt ?? current.ObservedAt, current.PacketId);
                preview = current;
                status.Text = selected is null ? $"New packet preview — {current.Snapshot.Receipts.Length} receipts. Issuing assigns these receipts permanently; printing is not bank confirmation." : $"BP-{selected.PacketId:000000} · {selected.ReceiptCount} receipts · {selected.IssuanceCount} prior issuance(s) · Latest: {selected.LatestOutcome.Replace('_',' ')}. Original snapshot only; later corrections not included.";
            }
            if (queue.WaitingCount > 0) status.Text += " Waiting receipts remain outstanding: " + string.Join(", ", queue.Items.Where(x => x.QueueStatus != "ready").Take(8).Select(x => $"{x.ReceiptNumber:000000} ({x.QueueStatus.Replace('_', ' ')})")) + (queue.WaitingCount > 8 ? " …" : ".");
            if (queue.PendingIssuanceCount > 0) status.Text += " Resolve pending issuance(s) before new printing. Pending historical packets cannot be reprinted.";
            if (issuance.HasLegacyPending) status.Text += " Recover previous deposit document from Deposit Itemization before printing.";
            if (issuance.HasPending) status.Text += " Local recovery required; do not reprint blindly.";
        }
        async Task Run(Func<Task> action)
        {
            if (busy) return; busy = true; Enable();
            try { await action(); }
            catch (Exception ex) { preview = null; viewer.Document = null; queue = null; UpdateCounts(); status.Text = "Operation not confirmed: " + ex.Message + (issuance.HasPending ? " Recovery retained; use Recover issuance." : " Refresh before retrying."); }
            finally { busy = false; Enable(); }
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
            var result = await issuance.Print(preview, printer, issue =>
            {
                var rendered = IndependentBinderRenderer.Build(issue.Snapshot, branding, selected?.CreatedAt ?? issue.IssuedAt, issue.PacketId, issue);
                if (ControlledDepositIssuance.ValidatePrinter(dialog) != printer) throw new InvalidOperationException("Printer changed.");
                return () => dialog.PrintDocument(rendered.DocumentPaginator, $"NeoLaw TEST BP-{issue.PacketId:000000} ISS-{issue.IssuanceNo:000}");
            });
            lastResult.Text = result; await Check(historyMode);
        });
        close.Click += (_, _) => win.Close(); win.Closing += (_, e) => { if (busy) e.Cancel = true; };
        win.Loaded += async (_, _) => await Run(() => Check(historyMode));
        Enable(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(win); win.ShowDialog();
    }
}
