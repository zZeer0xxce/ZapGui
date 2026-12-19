using System;
using Avalonia.Media;

namespace ZapGui.Desktop.ViewModels;

public sealed partial record ActivityCell
{
    public IBrush Tint => new SolidColorBrush(Avalonia.Media.Color.Parse(Color == "Transparent" ? "#00000000" : Color));
}

public sealed partial record ActivitySlice
{
    public IBrush Tint => new SolidColorBrush(Avalonia.Media.Color.Parse(Color == "Transparent" ? "#00000000" : Color));
    public Geometry Arc
    {
        get
        {
            static double X(double u) => 70 + 59 * Math.Sin(2 * Math.PI * u);
            static double Y(double u) => 70 - 59 * Math.Cos(2 * Math.PI * u);
            var pad = Share >= 1 ? 0 : Math.Min(Share / 6, 0.003);
            var a = Begin + pad;
            var b = Begin + Share - pad;
            var mid = (a+b)/2;
            return StreamGeometry.Parse(FormattableString.Invariant($"M {X(a):F6},{Y(a):F6} A 59,59 0 0 1 {X(mid):F6},{Y(mid):F6} A 59,59 0 0 1 {X(b):F6},{Y(b):F6}"));
        }
    }
}
