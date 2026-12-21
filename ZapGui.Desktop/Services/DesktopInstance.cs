using System;
using System.Security.Principal;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ZapGui.Desktop.Services;

internal sealed class DesktopInstance : IDisposable
{
    private static DesktopInstance? _owner;
    private readonly EventWaitHandle _show;
    private readonly Mutex _gate;
    private RegisteredWaitHandle? _listener;
    private bool _closed;
    internal bool IsFirst { get; }

    internal DesktopInstance()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var id = WindowsIdentity.GetCurrent();
        var key = @"Local\ZapGui.Desktop." + id.User!.Value;
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".Show");
        _gate = new Mutex(false, key + ".Owner");
        try { IsFirst = _gate.WaitOne(0); }
        catch (AbandonedMutexException) { IsFirst = true; }
        if (IsFirst) _owner = this;
        else _show.Set();
    }

    internal static void Listen(Window window, Action restore)
    {
        var owner = _owner;
        if (owner == null || owner._listener != null) return;
        window.Closed += (_, _) => owner._closed = true;
        owner._listener = ThreadPool.RegisterWaitForSingleObject(owner._show,
            (_, _) => Dispatcher.UIThread.Post(() =>
            {
                if (!owner._closed) restore();
            }), null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _closed = true;
        _listener?.Unregister(null);
        if (IsFirst)
        {
            _owner = null;
            _gate.ReleaseMutex();
        }
        _gate.Dispose();
        _show.Dispose();
    }
}
