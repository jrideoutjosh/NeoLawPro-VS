using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoLaw.SharedUI;

// Read-only fixed-document preview. No search bar, no native print command.
// The owning workflow remains responsible for controlled issuance and printing.
public sealed class PagedDocumentPreview : UserControl
{
    private readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.DimGray, Padding = new Thickness(10) };
    private readonly DocumentPageView page = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBox number = new() { Width = 44, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock count = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
    private readonly TextBlock zoomText = new() { VerticalAlignment = VerticalAlignment.Center, Width = 54, TextAlignment = TextAlignment.Center };
    private readonly Button first, previous, next, last, minus, plus, fitPage, fitWidth;
    private readonly StackPanel bar = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 5) };
    private FixedDocument? document;
    private int index;
    private double zoom = 75;
    private string fit = "";
    private bool updating;
    public PagedDocumentPreview()
    {
        var root = new DockPanel(); DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
        Button Add(string label, string tip, Action action)
        {
            var b = new Button { Content = label, ToolTip = tip, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(2, 0, 2, 0), MinHeight = 28 };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => action(); bar.Children.Add(b); return b;
        }
        first = Add("|◀", "First page", () => Go(0)); previous = Add("◀", "Previous page", () => Go(index - 1));
        bar.Children.Add(number); System.Windows.Automation.AutomationProperties.SetName(number, "Page number"); bar.Children.Add(count);
        next = Add("▶", "Next page", () => Go(index + 1)); last = Add("▶|", "Last page", () => Go(PageCount - 1));
        minus = Add("−", "Zoom out", () => Zoom = zoom - 10); bar.Children.Add(zoomText); plus = Add("+", "Zoom in", () => Zoom = zoom + 10);
        fitPage = Add("Fit page", "Fit entire page", () => { fit = "page"; ResizePage(); });
        fitWidth = Add("Fit width", "Fit page width", () => { fit = "width"; ResizePage(); });
        number.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ReadNumber(); e.Handled = true; } };
        number.LostKeyboardFocus += (_, _) => ReadNumber();
        scroll.Content = page; root.Children.Add(scroll); Content = root;
        scroll.SizeChanged += (_, _) => { if (fit.Length > 0) ResizePage(); };
        Update();
    }
    public FixedDocument? Document
    {
        get => document;
        set
        {
            if (ReferenceEquals(document, value)) return;
            document = value; index = 0;
            page.DocumentPaginator = value?.DocumentPaginator;
            Update(); scroll.ScrollToTop(); scroll.ScrollToLeftEnd();
        }
    }
    public int PageCount => document?.Pages.Count ?? 0;
    public double Zoom { get => zoom; set { fit = ""; zoom = Math.Clamp(value, 25, 200); ResizePage(); } }
    private void ReadNumber()
    {
        if (updating) return;
        if (int.TryParse(number.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var n) && n >= 1 && n <= PageCount) Go(n - 1);
        else Update();
    }
    private void Go(int n)
    {
        if (PageCount == 0) return;
        index = Math.Clamp(n, 0, PageCount - 1); Update(); scroll.ScrollToTop();
    }
    private void ResizePage()
    {
        var size = document?.DocumentPaginator.PageSize ?? new Size(816, 1056);
        if (size.Width <= 0 || size.Height <= 0 || !double.IsFinite(size.Width) || !double.IsFinite(size.Height)) size = new Size(816, 1056);
        if (fit.Length > 0 && scroll.ActualWidth > 50 && scroll.ActualHeight > 50)
        {
            double ratio = (scroll.ActualWidth - 42) / size.Width;
            if (fit == "page") ratio = Math.Min(ratio, (scroll.ActualHeight - 34) / size.Height);
            zoom = Math.Clamp(ratio * 100, 25, 200);
        }
        page.Width = size.Width * zoom / 100; page.Height = size.Height * zoom / 100;
        zoomText.Text = $"{zoom:0}%";
    }
    private void Update()
    {
        updating = true;
        try
        {
            bool has = PageCount > 0;
            page.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (has) page.PageNumber = index;
            number.Text = has ? (index + 1).ToString(CultureInfo.CurrentCulture) : "—";
            count.Text = $"of {PageCount}";
            first.IsEnabled = previous.IsEnabled = has && index > 0;
            next.IsEnabled = last.IsEnabled = has && index + 1 < PageCount;
            number.IsEnabled = minus.IsEnabled = plus.IsEnabled = fitPage.IsEnabled = fitWidth.IsEnabled = has;
            ResizePage();
        }
        finally { updating = false; }
    }
}
