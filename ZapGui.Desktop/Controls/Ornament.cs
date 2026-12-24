using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.Controls;

public sealed class Ornament : Control
{
    public string Role { get; set; } = "avatar";
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Window? _window;
    private double _phase;

    public Ornament()
    {
        IsHitTestVisible = false;
        _timer.Tick += (_, _) => { _phase += .018; InvalidateVisual(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null) _window.PropertyChanged += WindowChanged;
        Appearance.Changed += Refresh;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Appearance.Changed -= Refresh;
        if (_window != null) _window.PropertyChanged -= WindowChanged;
        _window = null;
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == Window.WindowStateProperty) Refresh();
    }

    private int StyleIndex => Role switch
    {
        "power" => Appearance.Current.Power,
        "backdrop" => Appearance.Current.Backdrop,
        _ => Appearance.Current.Frame
    };

    private void Refresh()
    {
        _timer.Stop();
        if (StyleIndex != 0 && Appearance.Current.Animate &&
            _window is { IsVisible: true } && _window.WindowState != WindowState.Minimized)
            _timer.Start();
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        int kind = StyleIndex;
        if (kind == 0 || !IsEffectivelyVisible) return;
        var w = Bounds.Width;
        var h = Bounds.Height;
        double phase = Appearance.Current.Animate ? _phase : 0;
        var color = Color.Parse(kind == 3 ? "#96EBFF" : AccentPalette.Hex[Appearance.Current.Tone]);
        var brush = new SolidColorBrush(color);
        if (Role == "backdrop")
        {
            using var alpha = dc.PushOpacity(.20);
            if (kind == 1)
            {
                var fine = new Pen(brush,1);
                for (int j=0;j<9;j++)
                {
                    Point Pt(double x) => new(x,h*.62 + 20*Math.Sin(x*.012 + j*.19 + phase) + j*3);
                    for (int i=0;i<w;i+=12) dc.DrawLine(fine,Pt(i),Pt(i+12));
                }
            }
            else
                for (int i=1;i<=55;i++)
                {
                    var r = .7 + i%3*.55;
                    dc.DrawEllipse(brush,null,new Point((i*97.6+phase*6)%Math.Max(w,1), (i*61.3)%Math.Max(h,1)),r,r);
                }
            return;
        }
        var center = new Point(w/2,h/2);
        double radius = Math.Min(w,h)/2-2;
        if (radius < 3) return;
        var pen = new Pen(brush, radius < 30 ? 1 : 1.65);
        Point At(double a,double d) => new(center.X+Math.Cos(a)*d,center.Y+Math.Sin(a)*d);
        dc.DrawEllipse(null,pen,center,radius*.92,radius*.92);
        int n = kind == 1 ? 3 : kind == 2 ? 32 : 12;
        for(int i=0;i<n;i++)
        {
            var a = Math.Tau*i/n + phase;
            if (kind == 1)
            {
                var r = Math.Clamp(radius*.065,1.5,4);
                dc.DrawEllipse(brush,null,At(a,radius*.92),r,r);
            }
            else if (kind == 2)
                dc.DrawLine(pen,At(a,radius*.94),At(a,radius*(.98+.02*Math.Cos(4*a+phase))));
            else
            {
                var p = At(a,radius*.92);
                var white = new Pen(Brushes.White,1);
                for(int j=0;j<3;j++)
                {
                    double angle = a+j*Math.PI/3;
                    var d = new Vector(Math.Cos(angle),Math.Sin(angle))*radius*.115;
                    dc.DrawLine(white,p-d,p+d);
                }
            }
        }
    }
}
