using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace ZapGui.Desktop.Views;

public partial class LaunchConfirmation : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RectNative
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out RectNative rect);

    public LaunchConfirmation() => InitializeComponent();

    internal bool Approved { get; private set; }

    internal void Prepare(string folder, string config, Process parent, EventWaitHandle stop)
    {
        ConfigText.Text = config.ToUpperInvariant();
        FileText.Text = Path.Combine(folder, config + ".bat");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        var opened = false;
        var pending = false;
        var initialCheck = true;

        void ScheduleCenter()
        {
            if (!opened || pending) return;
            pending = true;
            Dispatcher.UIThread.Post(() =>
            {
                pending = false;
                if (opened && !parent.HasExited)
                    CenterOnParent(parent);
            }, DispatcherPriority.Loaded);
        }

        timer.Tick += (_, _) =>
        {
            if (parent.HasExited || stop.WaitOne(0))
            {
                Close();
                return;
            }
            if (initialCheck)
            {
                initialCheck = false;
                ScheduleCenter();
            }
        };
        Closed += (_, _) =>
        {
            opened = false;
            timer.Stop();
        };
        SizeChanged += (_, _) => ScheduleCenter();
        Opened += (_, _) =>
        {
            opened = true;
            timer.Start();
            ScheduleCenter();
            Activate();
            CancelAction.Focus();
        };
    }

    private void CenterOnParent(Process parent)
    {
        var handle = this.TryGetPlatformHandle();
        if (handle == null || handle.Handle == IntPtr.Zero) return;

        parent.Refresh();
        if (parent.HasExited ||
            !GetWindowRect(parent.MainWindowHandle, out var owner) ||
            !GetWindowRect(handle.Handle, out var dialog)) return;

        var width = dialog.Right - dialog.Left;
        var height = dialog.Bottom - dialog.Top;
        if (width <= 0 || height <= 0) return;

        var center = new PixelPoint(
            owner.Left + (owner.Right - owner.Left) / 2,
            owner.Top + (owner.Bottom - owner.Top) / 2);
        var screen = Screens.ScreenFromPoint(center);
        if (screen == null) return;

        var area = screen.WorkingArea;
        var x = Math.Clamp(center.X - width / 2, area.X, Math.Max(area.X, area.X + area.Width - width));
        var y = Math.Clamp(center.Y - height / 2, area.Y, Math.Max(area.Y, area.Y + area.Height - height));
        if (dialog.Left != x || dialog.Top != y)
            Position = new PixelPoint(x, y);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }
        base.OnKeyDown(e);
    }

    private void CancelClick(object? sender, RoutedEventArgs e) => Close();

    private void ConfirmClick(object? sender, RoutedEventArgs e)
    {
        Approved = true;
        Close();
    }
}
