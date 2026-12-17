using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ZapGui.Desktop.Controls;

public partial class WindowTitleBar : UserControl
{
    private Window? _window;

    public WindowTitleBar()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        _window = TopLevel.GetTopLevel(this) as Window;

        if (_window is null)
            return;

        _window.PropertyChanged += Window_PropertyChanged;

        UpdateWindowState();
    }

    protected override void OnDetachedFromVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        if (_window is not null)
            _window.PropertyChanged -= Window_PropertyChanged;

        _window = null;

        base.OnDetachedFromVisualTree(e);
    }

    private void Window_PropertyChanged(
        object? sender,
        AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty)
            UpdateWindowState();
    }

    private void UpdateWindowState()
    {
        if (_window is null)
            return;

        var isMaximized = _window.WindowState == WindowState.Maximized;

        MaximizeIcon.IsVisible = !isMaximized;
        RestoreIcon.IsVisible = isMaximized;

        ToolTip.SetTip(
            MaximizeButton,
            isMaximized ? "Восстановить" : "Развернуть");
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e)
    {
        if (_window is not null)
            _window.WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object? sender, RoutedEventArgs e)
    {
        if (_window is null)
            return;

        _window.WindowState = _window.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        _window?.Close();
    }
}