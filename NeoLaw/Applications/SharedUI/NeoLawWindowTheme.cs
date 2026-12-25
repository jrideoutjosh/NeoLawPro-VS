using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

namespace NeoLaw.SharedUI;

public static class NeoLawWindowTheme
{
    private const int ImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static bool _toolTipsInstalled;

    public static void InstallToolTips()
    {
        if (_toolTipsInstalled || Application.Current is null) return;
        // Keep native high-contrast tooltips available for accessibility.
        if (SystemParameters.HighContrast) return;
        var style = (Style)XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                   xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                   TargetType="{x:Type ToolTip}">
                <Setter Property="Background" Value="#162335"/>
                <Setter Property="Foreground" Value="#E7EDF5"/>
                <Setter Property="BorderBrush" Value="#476077"/>
                <Setter Property="BorderThickness" Value="1"/>
                <Setter Property="Padding" Value="10,7"/>
                <Setter Property="FontFamily" Value="Segoe UI"/>
                <Setter Property="FontSize" Value="12"/>
                <Setter Property="MaxWidth" Value="420"/>
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="{x:Type ToolTip}">
                            <Border Background="{TemplateBinding Background}"
                                    BorderBrush="{TemplateBinding BorderBrush}"
                                    BorderThickness="{TemplateBinding BorderThickness}"
                                    Padding="{TemplateBinding Padding}" CornerRadius="3"
                                    SnapsToDevicePixels="True">
                                <ContentPresenter ContentSource="Content" TextBlock.Foreground="{TemplateBinding Foreground}">
                                    <ContentPresenter.Resources>
                                        <DataTemplate DataType="{x:Type sys:String}" xmlns:sys="clr-namespace:System;assembly=mscorlib">
                                            <TextBlock Text="{Binding}" TextWrapping="Wrap" Foreground="#E7EDF5"/>
                                        </DataTemplate>
                                    </ContentPresenter.Resources>
                                </ContentPresenter>
                            </Border>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
            """);
        Application.Current.Resources[typeof(ToolTip)] = style;
        _toolTipsInstalled = true;
    }

    public static void Attach(Window window)
    {
        // The original native chrome stays intact: resizing, snapping, system menu,
        // minimize/maximize/close and taskbar behavior remain Windows-managed.
        window.SourceInitialized += (_, _) => ApplyCaption(window);
        window.Loaded += (_, _) => ApplyCaption(window);
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) ApplyCaption(window);
        ApplyIcon(window);
    }

    private static void ApplyCaption(Window window)
    {
        Debug.WriteLine($"NeoLaw caption: Windows {Environment.OSVersion.Version}; high contrast={SystemParameters.HighContrast}");
        if (SystemParameters.HighContrast) return;
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return;
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (Set(hwnd, ImmersiveDarkMode, 1) < 0)
            Set(hwnd, 19, 1); // Best-effort legacy Windows 10 fallback.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        Set(hwnd, CaptionColor, ColorRef(0x0B, 0x10, 0x19));
        Set(hwnd, TextColor, ColorRef(0xE7, 0xED, 0xF5));
        Set(hwnd, BorderColor, ColorRef(0x47, 0x60, 0x77));
    }

    private static int ColorRef(int r, int g, int b) => r | (g << 8) | (b << 16);
    private static int Set(IntPtr hwnd, int attribute, int value)
    {
        int result = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        Debug.WriteLine($"NeoLaw caption attribute {attribute}: 0x{result:X8}");
        return result;
    }

    private static void ApplyIcon(Window window)
    {
        try
        {
            if (window.Icon is not null) return;
            if (window.Owner?.Icon is BitmapSource ownerIcon) { window.Icon = ownerIcon; return; }
            // Plain WPF dialog windows belong to PresentationFramework, not MetroShell.
            var appWindow = Application.Current?.MainWindow;
            if (appWindow is not null && appWindow != window && appWindow.Icon is not null) { window.Icon = appWindow.Icon; return; }
            string? assembly = (appWindow ?? window).GetType().Assembly.GetName().Name;
            var uri = new Uri($"/{assembly};component/Branding/App.ico", UriKind.Relative);
            var resource = Application.GetResourceStream(uri);
            if (resource is null) return;
            using var stream = resource.Stream;
            var icon = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            icon.Freeze();
            window.Icon = icon;
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            // A missing/invalid optional icon must not prevent the POS from opening.
            Debug.WriteLine("NeoLaw branding icon unavailable: " + ex.GetType().Name);
        }
    }
}
