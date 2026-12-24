using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace ZapGui.Desktop.Services;

internal sealed class WindowsTrayIcon : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public uint Size;
        public IntPtr Window;
        public uint Id, Flags, Callback;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr Balloon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint { public int X, Y; }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", ExactSpelling = true)]
    private static extern bool Notify(uint operation, ref Data data);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    private static extern IntPtr Send(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out CursorPoint point);

    private readonly Window _window;
    private readonly uint _taskbar = RegisterWindowMessage("TaskbarCreated");
    private readonly Action _open;
    private readonly Action<PixelPoint> _menu;
    private readonly Action _lost;
    private Data _data;
    private bool _closed;

    internal WindowsTrayIcon(Window window, Action open, Action<PixelPoint> menu, Action lost)
    {
        _window = window;
        _open = open;
        _menu = menu;
        _lost = lost;
        var hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero) throw new InvalidOperationException();
        var icon = Send(hwnd, 0x7F, IntPtr.Zero, IntPtr.Zero);
        if (icon == IntPtr.Zero) icon = Send(hwnd, 0x7F, new IntPtr(1), IntPtr.Zero);
        if (icon == IntPtr.Zero) throw new InvalidOperationException();
        _data = new Data
        {
            Size = (uint)Marshal.SizeOf<Data>(), Window = hwnd, Id = 37, Flags = 7,
            Callback = 0x8000 + 0x371, Icon = icon, Tip = "ZapGui", Info = "", Title = ""
        };
        Win32Properties.AddWndProcHookCallback(window, Handle);
        if (!Notify(0, ref _data))
        {
            Win32Properties.RemoveWndProcHookCallback(window, Handle);
            throw new InvalidOperationException();
        }
    }

    internal void RefreshIcon()
    {
        if (_closed) return;
        var icon=Send(_data.Window,0x7F,IntPtr.Zero,IntPtr.Zero);
        if (icon==IntPtr.Zero) icon=Send(_data.Window,0x7F,new IntPtr(1),IntPtr.Zero);
        if (icon==IntPtr.Zero) return;
        _data.Icon=icon;
        var update=_data;
        update.Flags=2;
        Notify(1,ref update);
    }

    internal void SetTip(string tip)
    {
        if (_closed || _data.Tip == tip) return;
        _data.Tip = tip;
        var update = _data;
        update.Flags = 4;
        Notify(1, ref update);
    }

    private IntPtr Handle(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_closed) return IntPtr.Zero;
        if (_taskbar != 0 && msg == _taskbar)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (!_closed && !Notify(0, ref _data) && !Notify(1, ref _data)) _lost();
            });
        }
        else if (msg == _data.Callback && wParam.ToInt64() == _data.Id)
        {
            handled = true;
            var code = lParam.ToInt64();
            if (code == 0x202 || code == 0x401)
                Dispatcher.UIThread.Post(() => { if (!_closed) _open(); });
            else if ((code == 0x205 || code == 0x7B) && GetCursorPos(out var p))
                Dispatcher.UIThread.Post(() => { if (!_closed) _menu(new PixelPoint(p.X, p.Y)); });
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        Notify(2, ref _data);
        Win32Properties.RemoveWndProcHookCallback(_window, Handle);
    }
}
