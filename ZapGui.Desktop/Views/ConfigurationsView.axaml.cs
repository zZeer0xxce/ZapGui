using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ZapGui.Desktop.Views;

public partial class ConfigurationsView : UserControl
{
    private static readonly string[] Hints =
    [
        "Поиск конфигурации",
        "Попробуйте «ALT»",
        "Найти по названию",
        "Например, «general»"
    ];

    private readonly DispatcherTimer _timer = new();
    private readonly Stopwatch _clock = new();
    private readonly TranslateTransform _pulsePosition = new();
    private readonly TranslateTransform _wavePosition = new();
    private readonly GradientStop _solid = new() { Color = Colors.White, Offset = 0 };
    private readonly GradientStop _clear = new() { Color = Colors.Transparent, Offset = 1 };
    private bool _attached;
    private bool _editing;
    private int _hint;
    private int _editIndex;
    private double _delay;
    private bool _initialHint;

    public ConfigurationsView()
    {
        InitializeComponent();
        Pulse.RenderTransform = _pulsePosition;
        Wave.RenderTransform = _wavePosition;
        Suggestion.OpacityMask = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops = new GradientStops { _solid, _clear }
        };
        _timer.Tick += (_, _) => Draw();
        SearchInput.PropertyChanged += (_, e) =>
        {
            if (!_attached || e.Property != TextBox.TextProperty) return;
            _editing = true;
            _editIndex = -1;
            _hint = 0;
            _initialHint = false;
            _delay = 1100;
            Wave.Opacity = Suggestion.Opacity = 0;
            _clock.Restart();
            Schedule(16);
        };
        AttachedToVisualTree += (_, _) =>
        {
            _attached = true;
            _editing = false;
            _hint = 0;
            _initialHint = true;
            _delay = 1500;
            Pulse.Opacity = Wave.Opacity = 0;
            Suggestion.Text = Hints[0];
            Suggestion.Opacity = 1;
            _clear.Offset = _solid.Offset = 1;
            _clock.Restart();
            if (string.IsNullOrEmpty(SearchInput.Text)) Schedule(1500);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _attached = false;
            _timer.Stop();
            _clock.Reset();
        };
    }

    private void Schedule(double milliseconds)
    {
        var interval = TimeSpan.FromMilliseconds(Math.Max(16, milliseconds));
        if (_timer.Interval != interval) _timer.Interval = interval;
        if (!_timer.IsEnabled) _timer.Start();
    }

    private static double Ease(double value)
    {
        var x = Math.Clamp(value, 0, 1);
        return x * x * (3 - 2 * x);
    }

    private double EditPosition()
    {
        var presenter = SearchInput.FindDescendantOfType<TextPresenter>();
        if (presenter == null) return 44;
        if (_editIndex < 0) _editIndex = SearchInput.CaretIndex;
        var index = Math.Clamp(_editIndex, 0, presenter.Text?.Length ?? 0);
        var rect = presenter.TextLayout.HitTestTextPosition(index);
        var origin = presenter.TranslatePoint(new Point(rect.X, 0), LightTrack);
        return Math.Clamp((origin?.X ?? 44) - (index > 0 ? 3 : 0), 40, Math.Max(40, LightTrack.Bounds.Width - 12));
    }

    private void Draw()
    {
        var ms = _clock.Elapsed.TotalMilliseconds;
        if (_editing)
        {
            if (ms < 520)
            {
                _pulsePosition.X = EditPosition() - 56;
                Pulse.Opacity = 1 - Ease((ms - 95) / 425);
                return;
            }
            Pulse.Opacity = 0;
            _editing = false;
        }
        if (!string.IsNullOrEmpty(SearchInput.Text))
        {
            _timer.Stop();
            return;
        }
        if (ms < _delay)
        {
            Schedule(_delay - ms);
            return;
        }

        var t = ms - _delay;
        if (_initialHint)
        {
            Suggestion.Opacity = 1 - Ease(t / 340);
            if (t >= 340)
            {
                _initialHint = false;
                _hint = 1;
                _delay = 0;
                _clock.Restart();
            }
            Schedule(16);
            return;
        }

        if (t >= 4200)
        {
            _hint = (_hint + 1) % Hints.Length;
            _delay = 0;
            _clock.Restart();
            t = 0;
        }
        Suggestion.Text = Hints[_hint];
        var width = Math.Max(1, Suggestion.Bounds.Width);
        var progress = Math.Clamp(t / 1150, 0, 1);
        var edge = (width + 42) * progress;
        _solid.Offset = Math.Clamp((edge - 42) / width, 0, 1);
        _clear.Offset = Math.Clamp(edge / width, 0, 1);
        Suggestion.Opacity = Ease(t / 240) * (1 - Ease((t - 3550) / 520));
        _wavePosition.X = 46 + edge - 104 + 80 * Ease((t - 1050) / 450);
        Wave.Opacity = Ease(t / 300) * (1 - Ease((t - 860) / 660));
        Schedule(t >= 1520 && t < 3550 ? 3550 - t : 16);
    }
}
