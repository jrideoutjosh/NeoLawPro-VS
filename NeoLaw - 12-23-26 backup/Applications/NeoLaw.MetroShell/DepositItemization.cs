using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
        double[] shares = [.13, .32, .10, .18, .14, .13];
        for (int i = 0; i < shares.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width * shares[i]) });
            var cell = new Border
            {
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(i == 0 ? 0.6 : 0, 0, 0.6, 0.6),
                Padding = new Thickness(4, 3, 4, 3),
                Child = Text(values[i], header ? 10 : 11, header, i == 5 ? TextAlignment.Right : TextAlignment.Left)
            };
            Grid.SetColumn(cell, i); grid.Children.Add(cell);
        }
        return grid;
    }
    private static StackPanel Header(DepositDocument doc, ReceiptBranding branding, double width)
    {
        var panel = new StackPanel { Width = width };
        panel.Children.Add(Text("TEST COPY — INTERNAL WORKSHEET ONLY", 10, true, TextAlignment.Center));
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        if (ReceiptLayouts.Logo(branding) is ImageSource logo) grid.Children.Add(new Image { Source = logo, Width = 52, Height = 52, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        var center = new StackPanel(); Grid.SetColumn(center, 1); grid.Children.Add(center);
        center.Children.Add(Text(branding.FirmName, 19, true, TextAlignment.Center)); center.Children.Add(Text((branding.Address ?? "").Replace("/n", "\n"), 10, false, TextAlignment.Center)); center.Children.Add(Text(branding.Telephone, 10, false, TextAlignment.Center)); panel.Children.Add(grid);
        panel.Children.Add(Text(doc.Fund.ToUpperInvariant() + " DEPOSIT ITEMIZATION", 15, true, TextAlignment.Center)); panel.Children.Add(Rule());
        panel.Children.Add(Text($"Group {doc.GroupLabel}   |   Intended deposit date: {doc.DepositDate:MM/dd/yyyy}", 12, true));
        panel.Children.Add(Text("Reference: " + (string.IsNullOrWhiteSpace(doc.Reference) ? "—" : doc.Reference), 11));
        panel.Children.Add(Text("Prepared deposit — not bank confirmation", 10));
        panel.Children.Add(Row(width, ["Receipt / line", "Client / payer", "Attorney", "Method", "Reference", "Amount"], true)); return panel;
    }
    private static StackPanel Summary(DepositDocument doc, double width)
    {
        var panel = new StackPanel { Width = width }; panel.Children.Add(Rule());
        panel.Children.Add(Text("Cash subtotal: " + Money(doc.CashTotal), 12, false, TextAlignment.Right));
        panel.Children.Add(Text("Check / equivalent subtotal: " + Money(doc.CheckTotal), 12, false, TextAlignment.Right));
        panel.Children.Add(Text("TOTAL DEPOSIT: " + Money(doc.Total), 20, true, TextAlignment.Right));
        panel.Children.Add(Text($"{doc.ReceiptCount} receipts · {doc.InstrumentCount} instruments", 11, false, TextAlignment.Right));
        panel.Children.Add(Text("Bank acknowledgment / reference: __________________________________________", 11));
        panel.Children.Add(Text("Verified by: ___________________________    Date: __________________________", 11));
        return panel;
    }
    private static double HeightOf(FrameworkElement element, double width)
    { element.Measure(new Size(width, double.PositiveInfinity)); return element.DesiredSize.Height; }
    private static Grid ItemRow(DepositInstrument item, double width) => Row(width, [
        item.ReceiptLabel,item.ClientName+(item.ThirdParty?"\nPayer: "+item.Payer:""),item.Attorneys,item.Method,item.Reference,Money(item.Amount)]);
    internal static FixedDocument Build(DepositDocument doc, ReceiptBranding branding)
    {
        doc.Validate(); const double pageWidth = 816, pageHeight = 1056, margin = 48, width = pageWidth - 2 * margin, footerHeight = 30;
        double bottom = pageHeight - margin - footerHeight;
        var prototype = Header(doc, branding, width); var headHeight = HeightOf(prototype, width);
        var summaryHeight = HeightOf(Summary(doc, width), width);
        double room = bottom - margin - headHeight - summaryHeight - 12;
        if (room < 50) throw new InvalidDataException("Header leaves no printable room.");
        var batches = new List<List<DepositInstrument>>(); var batch = new List<DepositInstrument>(); double used = 0;
        foreach (var item in doc.Items)
        {
            double h = HeightOf(ItemRow(item, width), width) + 1;
            if (h > room) throw new InvalidDataException("An item exceeds printable page height.");
            if (batch.Count > 0 && used + h > room) { batches.Add(batch); batch = new List<DepositInstrument>(); used = 0; }
            batch.Add(item); used += h;
        }
        if (batch.Count > 0) batches.Add(batch);
        var fixedDoc = new FixedDocument(); fixedDoc.DocumentPaginator.PageSize = new Size(pageWidth, pageHeight);
        for (int i = 0; i < batches.Count; i++)
        {
            var page = new FixedPage { Width = pageWidth, Height = pageHeight, Background = Brushes.White };
            void Place(UIElement element, double y) { FixedPage.SetLeft(element, margin); FixedPage.SetTop(element, y); page.Children.Add(element); }
            var rows = Header(doc, branding, width); foreach (var item in batches[i]) rows.Children.Add(ItemRow(item, width)); Place(rows, margin);
            if (i == batches.Count - 1) Place(Summary(doc, width), bottom - summaryHeight);
            else Place(Text("Continued on next page — deposit grand total on final page.", 11, true), bottom - 20);
            var footer = Text($"NeoLaw · {doc.GroupLabel} · Page {i + 1} of {batches.Count}", 10, false, TextAlignment.Center); footer.Width = width; Place(footer, pageHeight - margin - 24);
            var content = new PageContent(); ((IAddChild)content).AddChild(page); fixedDoc.Pages.Add(content);
        }
        return fixedDoc;
    }
    internal static void Show(Window owner, DepositDocument doc)
    {
        doc.Validate(); var branding = ReceiptDocumentRenderer.ReadBranding(); var document = Build(doc, branding);
        var window = new Window { Owner = owner, Title = $"{doc.GroupLabel} · Deposit itemization · TEST ONLY", Width = 850, Height = 790, MaxHeight = SystemParameters.WorkArea.Height, MaxWidth = SystemParameters.WorkArea.Width, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Brushes.Black };
        var panel = new DockPanel(); var top = new StackPanel { Margin = new Thickness(10) }; var buttons = new WrapPanel();
        var print = new Button { Content = "Print / PDF…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) }; var close = new Button { Content = "Close", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
        var ticketProof = new Button { Content = "Bank ticket proof…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
        var evidence = new Button { Content = "Bank acknowledgment…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) };
        evidence.Click += (_, _) => DepositEvidence.Show(window, doc);
        buttons.Children.Add(print); buttons.Children.Add(ticketProof); buttons.Children.Add(evidence); var refresh = new Button { Content = "Refresh return status", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 4) }; buttons.Children.Add(refresh); buttons.Children.Add(close); top.Children.Add(buttons);

        var status = Text("Checking deposit return status…", 12); top.Children.Add(status); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        panel.Children.Add(new DocumentViewer { Document = document, Zoom = 75 }); window.Content = panel;
        FinancialCorrections.BlockViewerPrinting(window);
        CorrectionDepositReview? review = null; bool busy = false;
        void Enable() { print.IsEnabled = ticketProof.IsEnabled = !busy && review != null && review.Returns.Length == 0; refresh.IsEnabled = evidence.IsEnabled = close.IsEnabled = !busy; }
        async System.Threading.Tasks.Task Check() { review = null; review = await FinancialCorrections.LoadDeposit(doc); status.Text = review.Returns.Length == 0 ? "Letter-size itemization · prepared deposit only · bank reconciliation pending" : review.Warning + " Printing and bank ticket blocked; historical preview retained."; }
        async System.Threading.Tasks.Task Run(Func<System.Threading.Tasks.Task> action) { if (busy) return; busy = true; Enable(); try { await action(); } catch (Exception ex) { review = null; status.Text = "Deposit status or operation unavailable. Printing blocked until verified. " + ex.Message; } finally { busy = false; Enable(); } }
        refresh.Click += async (_, _) => await Run(Check); window.Loaded += async (_, _) => await Run(Check);
        window.Closing += (_, e) => { if (busy) e.Cancel = true; };
        ticketProof.Click += async (_, _) => await Run(async () => { await Check(); if (review!.Returns.Length == 0) { DepositTicketProof.Show(window, doc); await Check(); } });
        Enable();
        close.Click += (_, _) => window.Close();
        print.Click += async (_, _) => await Run(async () =>
        {
            try
            {
                var dialog = new PrintDialog(); if (dialog.ShowDialog() != true) { status.Text = "Print cancelled; deposit unchanged."; return; }
                var ticket = dialog.PrintTicket; var caps = dialog.PrintQueue.GetPrintCapabilities(ticket);
                var media = ticket.PageMediaSize; double w = media?.Width ?? caps.OrientedPageMediaWidth ?? 0, h = media?.Height ?? caps.OrientedPageMediaHeight ?? 0;
                var area = caps.PageImageableArea;
                if (Math.Abs(w - 816) > 5 || Math.Abs(h - 1056) > 5 || area == null || area.OriginWidth > 48 || area.OriginHeight > 48 || area.OriginWidth + area.ExtentWidth < 768 || area.OriginHeight + area.ExtentHeight < 1008)
                    throw new InvalidOperationException("Select portrait US Letter with printable margins of at most 0.5 inch.");
                await Check(); if (review!.Returns.Length > 0) return;
                dialog.PrintDocument(Build(doc, branding).DocumentPaginator, $"NeoLaw TEST {doc.GroupLabel} itemization"); status.Text = "Print job submitted; bank deposit status unchanged.";
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Deposit print: " + ex.GetType().Name); status.Text = "Print unsuccessful. Check portrait US Letter and return status before retrying. " + ex.Message; }
        });
        NeoLaw.SharedUI.NeoLawWindowTheme.Attach(window); window.ShowDialog();
    }
}
