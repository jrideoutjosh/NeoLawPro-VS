using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NeoLaw.MetroShell;

// All financial data originates in the one hashed packet snapshot. No per-receipt HTTP reads.
internal static class BinderPacket
{
    internal const double FooterReserve = 72;
    private const double PageWidth = 816, PageHeight = 1056;
    private static readonly Size Letter = new(PageWidth, PageHeight);

    internal static PostedReceiptDocument[] ValidateReceipts(DocumentSnapshot snapshot, DateTimeOffset observedAt)
    {
        if (snapshot.DocumentType != ControlledDepositIssuance.BinderType || snapshot.SchemaVersion != 1 ||
            snapshot.ActivitySheetPolicy != "trust_and_operating" || snapshot.Receipts is not { Length: > 0 } || observedAt == default)
            throw new InvalidDataException("Invalid binder packet snapshot or activity sheet policy.");
        var d = snapshot.DepositSnapshot;
        var group = d.Document;
        group.Validate(); DepositItemization.ValidateReview(group, d.CorrectionReview);
        var numbers = group.Items.Select(x => x.ReceiptNumber).Distinct().OrderBy(x => x).ToArray();
        if (snapshot.Receipts.Length != group.ReceiptCount || snapshot.Receipts.Any(x => x is null) ||
            !snapshot.Receipts.Select(x => x.ReceiptNumber).SequenceEqual(numbers))
            throw new InvalidDataException("Packet receipt membership mismatch.");
        // SQL deliberately removes snapshotAt from each receipt so the hash remains stable.
        var receipts = snapshot.Receipts.Select(r => r with { SnapshotAt = observedAt }).ToArray();
        foreach (var r in receipts)
        {
            ReceiptDocumentRenderer.Validate(r); IndividualTrustActivity.ValidateGroup(r, group, requireEligibility: false);
            foreach (var item in group.Items.Where(x => x.ReceiptNumber == r.ReceiptNumber))
            {
                if (item.ReceiptDate != r.ReceiptDate || item.ClientName != r.ClientName)
                    throw new InvalidDataException("Packet receipt identity mismatch.");
                var e = r.Correction!.Events.SingleOrDefault(x => x.InstrumentLines.Contains(item.LineNo));
                var returned = d.CorrectionReview.Returns.SingleOrDefault(x => x.ReceiptNumber == r.ReceiptNumber && x.LineNo == item.LineNo);
                if ((e is null) != (returned is null) || (e is not null && (e.Kind != "return" || returned!.CorrectionId != e.CorrectionId || returned.EffectiveDate != e.EffectiveDate || returned.Reason != e.Reason || returned.Amount != item.Amount)))
                    throw new InvalidDataException("Packet correction membership mismatch.");
            }
        }
        return receipts;
    }

    private sealed record WorksheetPage(FlowDocument Document, DocumentPaginator Paginator, DocumentPage Page, long ReceiptNumber);

    internal static FixedDocument Build(DocumentSnapshot snapshot, ReceiptBranding branding, DateTimeOffset at, DocumentIssue? issue = null)
    {
        if (issue is not null && (issue.DocumentType != ControlledDepositIssuance.BinderType || issue.Snapshot != snapshot || issue.IssuedAt != at))
            throw new InvalidDataException("Packet issuance identity mismatch.");
        var receipts = ValidateReceipts(snapshot, at);
        var d = snapshot.DepositSnapshot;
        var group = d.Document;
        var pages = new List<WorksheetPage>();
        foreach (var receipt in receipts)
        {
            var sheet = IndividualTrustActivity.Build(receipt, branding, Letter, issue is { IssuanceNo: > 1 }, group, controlledPacket: true);
            var paginator = ((IDocumentPaginatorSource)sheet).DocumentPaginator;
            paginator.PageSize = Letter; paginator.ComputePageCount();
            if (!paginator.IsPageCountValid || paginator.PageCount < 1)
                throw new InvalidDataException("Worksheet pagination unavailable.");
            for (int n = 0; n < paginator.PageCount; n++)
            {
                var page = paginator.GetPage(n);
                if (page == DocumentPage.Missing || page.Visual is null || Math.Abs(page.Size.Width - PageWidth) > 0.5 || Math.Abs(page.Size.Height - PageHeight) > 0.5)
                    throw new InvalidDataException("Worksheet page unavailable or not letter size.");
                pages.Add(new WorksheetPage(sheet, paginator, page, receipt.ReceiptNumber));
            }
        }
        // Keep the existing fixed itemization pages; append each already-paginated worksheet.
        // VisualBrush retains vector page visuals without reparenting a FlowDocument visual.
        var packet = DepositItemization.Build(group, branding, d.CorrectionReview, at, issue, pages.Count);
        int itemizationPages = packet.Pages.Count, total = itemizationPages + pages.Count;
        for (int n = 0; n < pages.Count; n++)
        {
            var source = pages[n];
            var page = new FixedPage { Width = PageWidth, Height = PageHeight, Background = Brushes.White };
            var body = new Rectangle
            {
                Width = PageWidth, Height = PageHeight,
                Tag = source, // Retain document, paginator and page for preview / XPS serialization lifetime.
                Fill = new VisualBrush(source.Page.Visual)
                {
                    ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, PageWidth, PageHeight),
                    ViewportUnits = BrushMappingMode.RelativeToBoundingBox, Viewport = new Rect(0, 0, 1, 1),
                    Stretch = Stretch.Fill, TileMode = TileMode.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top
                }
            };
            FixedPage.SetLeft(body, 0); FixedPage.SetTop(body, 0); page.Children.Add(body);
            string pageLabel = $"Receipt {source.ReceiptNumber:000000} · Page {itemizationPages + n + 1} of {total}";
            var footer = new TextBlock
            {
                Text = issue is null
                    ? $"PREVIEW — NOT ISSUED · BINDER PACKET · {group.GroupLabel}\n{pageLabel}"
                    : $"CONTROLLED BINDER PACKET · {group.GroupLabel} · REV-{issue.RevisionNo:000} · ISS-{issue.IssuanceNo:000}\nIssued by: {issue.StaffName} · {issue.IssuedAt.ToLocalTime():MM/dd/yyyy HH:mm:ss zzz}\n{pageLabel}",
                Width = PageWidth - IndividualTrustActivity.BindingMargin - IndividualTrustActivity.OtherMargin,
                FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = Brushes.Black, Background = Brushes.White,
                TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
            };
            footer.Measure(new Size(footer.Width, double.PositiveInfinity));
            if (footer.DesiredSize.Height > FooterReserve - 8) throw new InvalidDataException("Packet footer exceeds reserved area.");
            FixedPage.SetLeft(footer, IndividualTrustActivity.BindingMargin);
            FixedPage.SetTop(footer, PageHeight - IndividualTrustActivity.OtherMargin - FooterReserve + 4);
            page.Children.Add(footer);
            var content = new PageContent(); ((IAddChild)content).AddChild(page); packet.Pages.Add(content);
        }
        return packet;
    }
}
