using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

internal static class DepositItemization
{
    private static string Money(decimal amount) => ReceiptDocumentRenderer.Money(amount);
    private static TextBlock Text(string? text, double size = 12, bool bold = false, TextAlignment align = TextAlignment.Left) => new()
    {
        Text = text ?? "",
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = Brushes.Black,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = align,
        Margin = new Thickness(0, 2, 0, 2)
    };
    private static Border Rule() => new() { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 0, 0, 0.75), Margin = new Thickness(0, 3, 0, 3) };
    private static Grid Row(double width, string[] values, bool header = false)
    {
        var grid = new Grid { Width = width, Background = header ? Brushes.Gainsboro : Brushes.White };
        double[] shares = [.12, .24, .09, .14, .15, .13, .13];
        for (int i = 0; i < shares.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width * shares[i]) });
            var cell = new Border
            {
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(i == 0 ? 0.6 : 0, 0, 0.6, 0.6),
                Padding = new Thickness(4, 3, 4, 3),
                Child = Text(values[i], header ? 10 : 11, header, i == 6 ? TextAlignment.Right : TextAlignment.Left)
            };
            Grid.SetColumn(cell, i); grid.Children.Add(cell);
        }
        return grid;
    }
    private static StackPanel Header(DepositDocument doc, ReceiptBranding branding, double width, DateTimeOffset checkedAt, DocumentIssue? issue)
    {
        var panel = new StackPanel { Width = width };
        panel.Children.Add(Text(issue is null ? "TEST COPY — PREVIEW — NOT ISSUED" : "TEST COPY — CONTROLLED INTERNAL DOCUMENT", 10, true, TextAlignment.Center));
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        if (ReceiptLayouts.Logo(branding) is ImageSource logo) grid.Children.Add(new Image { Source = logo, Width = 52, Height = 52, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        var center = new StackPanel(); Grid.SetColumn(center, 1); grid.Children.Add(center);
        center.Children.Add(Text(branding.FirmName, 19, true, TextAlignment.Center)); center.Children.Add(Text((branding.Address ?? "").Replace("/n", "\n"), 10, false, TextAlignment.Center)); center.Children.Add(Text(branding.Telephone, 10, false, TextAlignment.Center)); panel.Children.Add(grid);
        panel.Children.Add(Text(doc.Fund.ToUpperInvariant() + " DEPOSIT ITEMIZATION", 15, true, TextAlignment.Center)); panel.Children.Add(Rule());
        panel.Children.Add(Text($"Group {doc.GroupLabel}   |   Intended deposit date: {doc.DepositDate:MM/dd/yyyy}", 12, true));
        panel.Children.Add(Text("Reference: " + (string.IsNullOrWhiteSpace(doc.Reference) ? "—" : doc.Reference), 11));
        panel.Children.Add(Text("Prepared by: " + (doc.PreparedBy ?? "—"), 11));
        panel.Children.Add(Text($"Financial snapshot as of: {checkedAt.ToLocalTime():MM/dd/yyyy HH:mm:ss zzz} · Not bank confirmation", 10));
        panel.Children.Add(Row(width, ["Receipt / line", "Client / payer", "Attorney", "Method / ref.", "Posted by", "Status", "Amount"], true)); return panel;
    }
    private static StackPanel Summary(DepositDocument doc, double width, CorrectionDepositReview review)
    {
        var panel = new StackPanel { Width = width }; panel.Children.Add(Rule());
        panel.Children.Add(Text("Cash subtotal: " + Money(doc.CashTotal), 12, false, TextAlignment.Right));
        panel.Children.Add(Text("Check / equivalent subtotal: " + Money(doc.CheckTotal), 12, false, TextAlignment.Right));
        panel.Children.Add(Text("ORIGINAL PREPARED DEPOSIT: " + Money(doc.Total), 16, true, TextAlignment.Right));
        decimal reversed = review.Returns.Sum(x => x.Amount);
        panel.Children.Add(Text("Subsequent instrument reversals: " + Money(reversed), 12, false, TextAlignment.Right));
        panel.Children.Add(Text("UNREVERSED RECEIPT CREDIT: " + Money(doc.Total - reversed), 16, true, TextAlignment.Right));
        if (reversed > 0) panel.Children.Add(Text("BANK REVIEW REQUIRED — original deposit membership and amount unchanged.", 11, true));
        panel.Children.Add(Text("Receipt-stage amounts only; not a bank balance or current client trust balance.", 10));
        panel.Children.Add(Text($"{doc.ReceiptCount} receipts · {doc.InstrumentCount} instruments", 11, false, TextAlignment.Right));
        panel.Children.Add(Text("Bank acknowledgment / reference: __________________________________________", 11));
        panel.Children.Add(Text("Verified by: ___________________________    Date: __________________________", 11));
        return panel;
    }
    private static double HeightOf(FrameworkElement element, double width)
    { element.Measure(new Size(width, double.PositiveInfinity)); return element.DesiredSize.Height; }
    private static Grid ItemRow(DepositInstrument item, double width, CorrectionDepositReview review)
    {
        var correction = review.Returns.SingleOrDefault(x => x.ReceiptNumber == item.ReceiptNumber && x.LineNo == item.LineNo);
        string status = correction is null ? "Not reversed" : $"Returned #{correction.CorrectionId}\n{correction.EffectiveDate:MM/dd/yyyy}\n{correction.Reason}";
        return Row(width, [item.ReceiptLabel, item.ClientName + (item.ThirdParty ? "\nPayer: " + item.Payer : ""), item.Attorneys,
            item.Method + (string.IsNullOrWhiteSpace(item.Reference) ? "" : "\n" + item.Reference), item.PostedByLabel, status, Money(item.Amount)]);
    }
    internal static void ValidateReview(DepositDocument doc, CorrectionDepositReview review)
    {
        if (!review.TestOnly || review.GroupId != doc.GroupId || review.RequestKey != doc.RequestKey || review.Returns is null ||
            review.Returns.Select(x => (x.ReceiptNumber, x.LineNo)).Distinct().Count() != review.Returns.Length ||
            review.Returns.Any(x => x.CorrectionId <= 0 || x.Amount <= 0 || !doc.Items.Any(i => i.ReceiptNumber == x.ReceiptNumber && i.LineNo == x.LineNo && i.Amount == x.Amount)) ||
            review.Returns.Sum(x => x.Amount) > doc.Total)
            throw new InvalidDataException("Deposit return status identity or totals mismatch.");
    }
    private static bool SameReview(CorrectionDepositReview a, CorrectionDepositReview b) =>
        a.GroupId == b.GroupId && a.RequestKey == b.RequestKey && a.Returns.OrderBy(x => x.ReceiptNumber).ThenBy(x => x.LineNo)
            .SequenceEqual(b.Returns.OrderBy(x => x.ReceiptNumber).ThenBy(x => x.LineNo));
    internal static FixedDocument Build(DepositDocument doc, ReceiptBranding branding, CorrectionDepositReview review, DateTimeOffset checkedAt, DocumentIssue? issue = null, int packetWorksheetPages = 0)
    {
        doc.Validate(); ValidateReview(doc, review); const double pageWidth = 816, pageHeight = 1056, margin = IndividualTrustActivity.OtherMargin, leftMargin = IndividualTrustActivity.BindingMargin, width = pageWidth - leftMargin - margin, footerHeight = 64;
        double bottom = pageHeight - margin - footerHeight;
        var prototype = Header(doc, branding, width, checkedAt, issue); var headHeight = HeightOf(prototype, width);
        var summaryHeight = HeightOf(Summary(doc, width, review), width);
        double room = bottom - margin - headHeight - summaryHeight - 12;
        if (room < 50) throw new InvalidDataException("Header leaves no printable room.");
        var batches = new List<List<DepositInstrument>>(); var batch = new List<DepositInstrument>(); double used = 0;
        foreach (var item in doc.Items)
        {
            double h = HeightOf(ItemRow(item, width, review), width) + 1;
            if (h > room) throw new InvalidDataException("An item exceeds printable page height.");
            if (batch.Count > 0 && used + h > room) { batches.Add(batch); batch = new List<DepositInstrument>(); used = 0; }
            batch.Add(item); used += h;
        }
        if (batch.Count > 0) batches.Add(batch);
        var fixedDoc = new FixedDocument(); fixedDoc.DocumentPaginator.PageSize = new Size(pageWidth, pageHeight);
        for (int i = 0; i < batches.Count; i++)
        {
            var page = new FixedPage { Width = pageWidth, Height = pageHeight, Background = Brushes.White };
            void Place(UIElement element, double y) { FixedPage.SetLeft(element, leftMargin); FixedPage.SetTop(element, y); page.Children.Add(element); }
            var rows = Header(doc, branding, width, checkedAt, issue); foreach (var item in batches[i]) rows.Children.Add(ItemRow(item, width, review)); Place(rows, margin);
            if (i == batches.Count - 1) Place(Summary(doc, width, review), bottom - summaryHeight);
            else Place(Text("Continued on next page — deposit grand total on final page.", 11, true), bottom - 20);
            string designation = packetWorksheetPages > 0 ? "BINDER PACKET" : "DEPOSIT ITEMIZATION";
            string pageLabel = $"Page {i + 1} of {batches.Count + packetWorksheetPages}";
            var footer = Text(issue is null
                ? $"PREVIEW — NOT ISSUED · {designation} · {doc.GroupLabel} · {pageLabel}"
                : $"CONTROLLED {designation} · {doc.GroupLabel} · REV-{issue.RevisionNo:000} · ISS-{issue.IssuanceNo:000}\nIssued by: {issue.StaffName} · {issue.IssuedAt.ToLocalTime():MM/dd/yyyy HH:mm:ss zzz}\n{pageLabel}", 10, false, TextAlignment.Center);
            footer.Width = width;
            if (HeightOf(footer, width) > footerHeight - 4) throw new InvalidDataException("Issuance footer exceeds printable area.");
            Place(footer, bottom + 4);
            var content = new PageContent(); ((IAddChild)content).AddChild(page); fixedDoc.Pages.Add(content);
        }
        return fixedDoc;
    }
    internal static void Show(Window owner, DepositDocument doc, bool startPacket = false, Action<string>? printResult = null)
    {
        doc.Validate(); var branding = ReceiptDocumentRenderer.ReadBranding();
        var window = new Window { Owner = owner, Title = $"{doc.GroupLabel} · Deposit itemization · TEST ONLY", Width = 850, Height = 790, MaxHeight = SystemParameters.WorkArea.Height, MaxWidth = SystemParameters.WorkArea.Width, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Brushes.Black };
        var panel = new DockPanel(); var top = new StackPanel { Margin = new Thickness(10) }; var buttons = new WrapPanel();
        var print = new Button { Content = "Issue & print…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) }; var close = new Button { Content = "Close", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
        var ticketProof = new Button { Content = "Bank ticket proof…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
        var evidence = new Button { Content = "Bank acknowledgment…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
        evidence.Click += (_, _) => DepositEvidence.Show(window, doc);
        var recover = new Button { Content = "Recover issuance…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) }; buttons.Children.Add(print); buttons.Children.Add(recover); buttons.Children.Add(ticketProof); buttons.Children.Add(evidence); var refresh = new Button { Content = "Refresh return status", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) }; buttons.Children.Add(refresh); buttons.Children.Add(close); top.Children.Add(buttons);

        var sheets = new Button { Content = "Individual Activity Sheets…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4), Visibility = IndividualTrustActivity.EligibleFund(doc.Fund) ? Visibility.Visible : Visibility.Collapsed };
        buttons.Children.Insert(buttons.Children.IndexOf(close), sheets);
        var packet = new Button { Content = "Legacy binder packet…", Visibility = Visibility.Collapsed, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
        buttons.Children.Insert(buttons.Children.IndexOf(close), packet);
        var status = Text("Checking deposit return status…", 12); top.Children.Add(status); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        var viewer = new DocumentViewer { Zoom = 75 }; panel.Children.Add(viewer); window.Content = panel;
        FinancialCorrections.BlockViewerPrinting(window);
        using var issuance = new ControlledDepositIssuance();
        CorrectionDepositReview? review = null; DocumentPreview? preview = null; bool busy = false, packetMode = false;
        if (packetMode) window.Title = $"{doc.GroupLabel} · Binder packet · TEST ONLY";
        string CurrentType() => packetMode ? ControlledDepositIssuance.BinderType : ControlledDepositIssuance.ItemizationType;
        FixedDocument Render(DocumentSnapshot snapshot, DateTimeOffset at, DocumentIssue? issue = null) => packetMode
            ? BinderPacket.Build(snapshot, branding, at, issue)
            : Build(snapshot.Document, branding, snapshot.CorrectionReview, at, issue);
        void Enable()
        {
            print.IsEnabled = !busy && issuance.CanPrintType(CurrentType()) && !issuance.HasPending && !issuance.HasIndependentPending && preview != null && viewer.Document != null;
            print.Content = packetMode ? "Issue & print binder packet…" : "Issue & print…";
            packet.Content = packetMode ? "Deposit itemization…" : "Binder packet…";
            packet.IsEnabled = !busy && (packetMode || (issuance.CanPrintType(ControlledDepositIssuance.BinderType) && IndividualTrustActivity.EligibleFund(doc.Fund)));
            recover.IsEnabled = !busy && issuance.CanPrint && issuance.HasPending;
            ticketProof.IsEnabled = !busy && review != null && review.Returns.Length == 0;
            refresh.IsEnabled = evidence.IsEnabled = close.IsEnabled = !busy;
            sheets.IsEnabled = !busy && review != null && IndividualTrustActivity.EligibleFund(doc.Fund);
        }
        async System.Threading.Tasks.Task Check()
        {
            review = null; preview = null; viewer.Document = null;
            if (issuance.CanPrintType(CurrentType()))
            {
                var current = await issuance.Preview(doc.GroupId, CurrentType());
                var deposit = current.Snapshot.DepositSnapshot;
                if (deposit.Document.RequestKey != doc.RequestKey || deposit.Document.Fund != doc.Fund) throw new InvalidDataException("Deposit identity changed.");
                viewer.Document = Render(current.Snapshot, current.ObservedAt);
                review = deposit.CorrectionReview; preview = current;
            }
            else
            {
                if (packetMode) throw new InvalidOperationException("Binder packet authorization required.");
                review = await FinancialCorrections.LoadDeposit(doc);
                viewer.Document = Build(doc, branding, review, DateTimeOffset.Now);
            }
            status.Text = (packetMode ? $"Binder packet · {preview!.Snapshot.Receipts!.Length} receipt worksheets · retain previously completed sheets. " : "") + (review.Returns.Length == 0 ? "Current itemization · bank reconciliation pending." : "Subsequent returns shown · bank review required. Bank ticket blocked.")
                + (issuance.HasPending ? " Unresolved issuance: use Recover issuance before printing." : issuance.HasIndependentPending ? " Recover independent binder issuance from the Deposits ribbon." : !issuance.CanPrint ? " Read-only: printing not authorized." : " Preview — not issued.");
        }
        async System.Threading.Tasks.Task Run(Func<System.Threading.Tasks.Task> action)
        {
            if (busy) return; busy = true; Enable();
            try { await action(); }
            catch (Exception ex) { preview = null; review = null; viewer.Document = null; status.Text = ex.Message + (issuance.HasPending ? " Exact issuance retained. Recover before printing; do not reprint blindly." : " Refresh before retrying."); }
            finally { busy = false; Enable(); }
        }
        refresh.Click += async (_, _) => await Run(Check); window.Loaded += async (_, _) => await Run(Check);
        packet.Click += async (_, _) => await Run(async () => { packetMode = !packetMode; window.Title = $"{doc.GroupLabel} · {(packetMode ? "Binder packet" : "Deposit itemization")} · TEST ONLY"; await Check(); });
        window.Closing += (_, e) => { if (busy) e.Cancel = true; };
        ticketProof.Click += async (_, _) => await Run(async () => { await Check(); if (review!.Returns.Length == 0) { DepositTicketProof.Show(window, doc); await Check(); } });
        sheets.Click += async (_, _) => await Run(async () => { await Check(); IndividualTrustActivity.Show(window, doc); await Check(); });
        recover.Click += async (_, _) => await Run(async () => { var result = await issuance.Recover(); await Check(); status.Text = result + " " + status.Text; });
        close.Click += (_, _) => window.Close(); Enable();
        print.Click += async (_, _) => await Run(async () =>
        {
            var previous = preview ?? throw new InvalidOperationException("Refresh the document before printing.");
            var dialog = new PrintDialog { UserPageRangeEnabled = false, SelectedPagesEnabled = false, CurrentPageEnabled = false };
            if (dialog.ShowDialog() != true) { status.Text = "Print cancelled; no issuance created."; return; }
            string printer = ControlledDepositIssuance.ValidatePrinter(dialog);
            await Check();
            if (preview!.SnapshotHash != previous.SnapshotHash) { status.Text = "Document changed. Review the refreshed preview and print again."; return; }
            var result = await issuance.Print(preview, printer, issue =>
            {
                var issued = Render(issue.Snapshot, issue.IssuedAt, issue);
                if (ControlledDepositIssuance.ValidatePrinter(dialog) != printer) throw new InvalidOperationException("Printer changed.");
                return () => dialog.PrintDocument(issued.DocumentPaginator, $"NeoLaw TEST {doc.GroupLabel} {issue.DocumentType} REV-{issue.RevisionNo:000} ISS-{issue.IssuanceNo:000}");
            });
            printResult?.Invoke(result);
            await Check(); status.Text = result + " " + status.Text;
        });
        NeoLaw.SharedUI.NeoLawWindowTheme.Attach(window); window.ShowDialog();
    }
}
