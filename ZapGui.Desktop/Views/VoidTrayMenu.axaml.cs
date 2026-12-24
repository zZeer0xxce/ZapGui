using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class VoidTrayMenu : Window
{
    private readonly Dictionary<string, Button> _actions = new();
    private HomeViewModel? _home;
    private bool _closed;

    public VoidTrayMenu()
    {
        InitializeComponent();
        _actions["open"] = OpenApp;
        _actions["hide"] = HideApp;
        _actions["power"] = PowerAction;
        _actions["restart"] = RestartAction;
        _actions["settings"] = Preferences;
        _actions["logs"] = Journal;
        _actions["exit"] = Quit;
        Pick.Click += (_, _) => Choose();
        BackAction.Click += (_, _) => Back();
        Deactivated += (_, _) => { if (!_closed && IsVisible) Hide(); };
        Closed += (_, _) => _closed = true;
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Left)
            {
                if (PickerPage.IsVisible) Back();
                else if (e.Key == Key.Escape) Hide();
                e.Handled = true;
            }
            else if (e.Key == Key.Right && Pick.IsFocused)
            {
                Choose();
                e.Handled = true;
            }
            else if (e.Key is Key.Up or Key.Down)
            {
                var buttons = new List<Button>();
                var panel = PickerPage.IsVisible ? Choices : MainPage.Content as StackPanel;
                if (PickerPage.IsVisible) buttons.Add(BackAction);
                if (panel == null) return;
                foreach (var item in panel.Children)
                    if (item is Button b && b.IsEnabled) buttons.Add(b);
                if (buttons.Count == 0) return;
                var index = buttons.FindIndex(b => b.IsFocused);
                var step = e.Key == Key.Down ? 1 : -1;
                var next = buttons[(Math.Max(index, step > 0 ? -1 : 0) + buttons.Count + step) % buttons.Count];
                next.Focus(NavigationMethod.Directional);
                next.BringIntoView();
                e.Handled = true;
            }
        };
    }

    internal void Connect(HomeViewModel home, Action<string> execute)
    {
        _home = home;
        foreach (var pair in _actions)
            pair.Value.Click += (_, _) =>
            {
                Hide();
                Dispatcher.UIThread.Post(() => execute(pair.Key));
            };
    }

    internal void UpdateState(string status, bool shown)
    {
        if (_home is not { } home || _closed) return;
        StateLabel.Text = status;
        StateDot.Fill = home.IsBusy ? Brushes.Gold : home.IsRunning ? Brushes.MediumSpringGreen : home.HasNotice ? Brushes.Salmon : Brushes.Gray;
        PowerActionLabel.Text = home.IsRunning ? "Остановить" : "Запустить";
        HideApp.IsEnabled = shown && !home.IsBusy;
        PickLabel.Text = "Конфигурация · " + (home.SelectedOption?.Label ?? "не выбрана");
        Pick.IsEnabled = home.CanSelect && home.Options.Length != 0;
        PowerAction.IsEnabled = home.CanToggle && !home.IsBusy;
        RestartAction.IsEnabled = home.IsRunning && !home.IsBusy;
        Quit.IsEnabled = !home.IsBusy;
        if (!Pick.IsEnabled && PickerPage.IsVisible) Back();
    }

    private void Back()
    {
        PickerPage.IsVisible = false;
        MainPage.IsVisible = true;
        if (IsVisible) Pick.Focus();
    }

    private void Choose()
    {
        if (_home is not { } home || !Pick.IsEnabled) return;
        Choices.Children.Clear();
        Button? selected = null;
        foreach (var option in home.Options)
        {
            var current = home.Configuration == option.FileName;
            var text = new StackPanel { Spacing = 2 };
            text.Children.Add(new TextBlock
            {
                Text = (current ? "✓  " : "") + option.Label,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = 13
            });
            if (option.Label != option.FileName)
                text.Children.Add(new TextBlock
                {
                    Text = option.FileName, FontSize = 11, Opacity = 0.65,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            var button = new Button { Content = text };
            if (current)
            {
                button.Classes.Add("chosen");
                selected = button;
            }
            button.Click += (_, _) =>
            {
                if (!home.CanSelect) return;
                home.SelectedOption = option;
                Hide();
            };
            Choices.Children.Add(button);
        }
        MainPage.IsVisible = false;
        PickerPage.IsVisible = true;
        ChoiceScroll.Offset = new Vector(0, 0);
        Dispatcher.UIThread.Post(() =>
        {
            if (_closed || !IsVisible || !PickerPage.IsVisible) return;
            var target = selected ?? BackAction;
            target.Focus();
            target.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    internal void Present(PixelPoint point, Window main)
    {
        var screen = main.Screens.ScreenFromPoint(point) ?? main.Screens.Primary;
        if (screen == null) throw new InvalidOperationException();
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        Width = Math.Min(318, area.Width / scale - 16);
        Height = Math.Min(444, area.Height / scale - 16);
        var w = (int)Math.Ceiling(Width * scale);
        var h = (int)Math.Ceiling(Height * scale);
        var x = Math.Clamp(point.X - w + 32, area.X + 4, area.X + area.Width - w - 4);
        var y = Math.Clamp(point.Y - h - 4, area.Y + 4, area.Y + area.Height - h - 4);
        var pos = new PixelPoint(x, y);
        Back();
        MainPage.Offset = new Vector(0, 0);
        Position = pos;
        if (!IsVisible) Show();
        Position = pos;
        Activate();
        OpenApp.Focus();
    }
}
