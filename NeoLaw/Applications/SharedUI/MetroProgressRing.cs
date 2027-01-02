using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoLaw.SharedUI;

// A staggered, accelerating orbit, with dots entering and leaving the arc.
// Timer runs only while actually visible; no permanent composition subscription.
public sealed class MetroProgressRing : FrameworkElement
{
    private readonly Stopwatch clock = new();
    private readonly DispatcherTimer timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(25) };
    public MetroProgressRing()
    {
        Width = Height = 52;
        timer.Tick += (_, _) => InvalidateVisual();
        Loaded += (_, _) => UpdateAnimation();
        Unloaded += (_, _) => { timer.Stop(); clock.Stop(); };
        IsVisibleChanged += (_, _) => UpdateAnimation();
    }
    private void UpdateAnimation()
    {
        if (IsLoaded && IsVisible) { if (!timer.IsEnabled) { clock.Restart(); timer.Start(); } }
        else { timer.Stop(); clock.Stop(); }
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double r = Math.Min(ActualWidth, ActualHeight) * .38;
        var brush = SystemParameters.HighContrast ? SystemColors.HighlightBrush : Brushes.LightSkyBlue;
        for (int i = 0; i < 6; i++)
        {
            double p = ((clock.Elapsed.TotalSeconds - i * .115) % 2.8 + 2.8) % 2.8 / 2.8;
            if (p >= .82) continue;
            double t = p / .82;
            // Fast exit, slower travel across the central part of the orbit.
            double angle = (-110 + 240 * t + 360 * Math.Pow(t, 5)) * Math.PI / 180;
            double opacity = Math.Min(1, Math.Min(t * 12, (1 - t) * 10));
            dc.PushOpacity(Math.Max(0, opacity));
            dc.DrawEllipse(brush, null, new Point(ActualWidth / 2 + r * Math.Cos(angle), ActualHeight / 2 + r * Math.Sin(angle)), 2.65, 2.65);
            dc.Pop();
        }
    }
}
