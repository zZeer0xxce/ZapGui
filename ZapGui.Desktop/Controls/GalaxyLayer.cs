using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.Controls;

public sealed class GalaxyLayer : Control
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly (double X, double Y, double R, int Plane)[] _stars = new (double,double,double,int)[185];
    private readonly IBrush[] _inks = [Brush.Parse("#60A6B8FF"), Brush.Parse("#9FCAC4FF"), Brush.Parse("#D6FFF5FF")];
    private readonly IBrush _violet = Cloud("#633B2186");
    private readonly IBrush _blue = Cloud("#492955A7");
    private readonly IBrush _rose = Cloud("#40562168");
    private Window? _owner;
    private double _phase;

    private static IBrush Cloud(string color) => new RadialGradientBrush
    {
        GradientStops = new GradientStops
        {
            new GradientStop(Color.Parse(color),0),
            new GradientStop(Colors.Transparent,1)
        }
    };

    public GalaxyLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        var random = new Random(2027);
        for (int i=0;i<_stars.Length;i++)
            _stars[i]=(random.NextDouble(),random.NextDouble(),.5+random.NextDouble()*.94,i%3);
        _timer.Tick += (_,_) => { _phase += .05; InvalidateVisual(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _owner = TopLevel.GetTopLevel(this) as Window;
        if (_owner != null) _owner.PropertyChanged += WindowChanged;
        Appearance.Changed += Sync;
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        Appearance.Changed -= Sync;
        if (_owner != null) _owner.PropertyChanged -= WindowChanged;
        _owner = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.IsVisibleProperty || e.Property == Window.WindowStateProperty) Sync();
    }

    private void Sync()
    {
        IsVisible = Appearance.Current.Tone == ThemeColors.Galaxy;
        _timer.Stop();
        if (IsVisible && Appearance.Current.Animate && _owner is { IsVisible:true } && _owner.WindowState != WindowState.Minimized)
            _timer.Start();
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height, t = _phase;
        if(w<=0 || h<=0 || Appearance.Current.Tone != ThemeColors.Galaxy) return;
        dc.DrawEllipse(_violet,null,new Point(w*(.72+.12*Math.Cos(t*.11)),h*.22),w*.48,h*.68);
        dc.DrawEllipse(_blue,null,new Point(w*.27,h*(.78+.12*Math.Sin(t*.16))),w*.52,h*.57);
        dc.DrawEllipse(_rose,null,new Point(w*.92,h*(.85+.08*Math.Cos(t*.18))),w*.40,h*.48);
        foreach (var s in _stars)
        {
            var p = new Point((s.X*w+t*(s.Plane+1)*1.6)%w, s.Y*h + 4*Math.Sin(s.X*20+t*.3));
            var r = s.R*(.81+.19*Math.Cos(t*1.7+s.Y*250));
            dc.DrawEllipse(_inks[s.Plane],null,p,r,r);
            if (s.Plane==2 && s.R>1.3)
            {
                dc.DrawEllipse(_inks[0],null,p,r*3.3,.46);
                dc.DrawEllipse(_inks[0],null,p,.46,r*3.3);
            }
        }
    }
}
