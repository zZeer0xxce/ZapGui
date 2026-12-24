using System;
using System.Diagnostics;
using ZapGui.Desktop.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ZapGui.Desktop.Controls;

public sealed class SnowLayer : Control
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch clock = new();
    private readonly (double X, double Y, double R, double Speed)[] flakes = new (double, double, double, double)[68];
    private Window? owner;

    public SnowLayer()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        var random = new Random();
        for (int i = 0; i < flakes.Length; i++)
        {
            double r = .7 + random.NextDouble() * 1.65;
            flakes[i] = (random.NextDouble(), random.NextDouble(), r, 13 + r * 14);
        }
        timer.Tick += (_, _) => InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        owner = TopLevel.GetTopLevel(this) as Window;
        if (owner != null) owner.PropertyChanged += WindowChanged;
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (owner != null) owner.PropertyChanged -= WindowChanged;
        owner = null;
        timer.Stop();
        clock.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && owner != null) Sync();
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == IsVisibleProperty || change.Property == Window.WindowStateProperty) Sync();
    }

    private void Sync()
    {
        if (IsVisible && owner is { IsVisible: true } && owner.WindowState != WindowState.Minimized)
        {
            clock.Start();
            if (!timer.IsEnabled) timer.Start();
        }
        else
        {
            timer.Stop();
            clock.Stop();
        }
    }

    public override void Render(DrawingContext context)
    {
        double t = clock.Elapsed.TotalSeconds;
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        using var opacity = context.PushOpacity(.48);
        var ink = Appearance.Current.Tone == ThemeColors.Frost ? Brushes.SteelBlue : Brushes.White;
        foreach (var f in flakes)
        {
            double x = f.X * w + 16 * Math.Sin(t * .55 + f.Y * 80);
            double y = (f.Y * (h + 8) + t * f.Speed) % (h + 8) - 4;
            context.DrawEllipse(ink, null, new Point(x, y), f.R, f.R);
        }
    }
}
