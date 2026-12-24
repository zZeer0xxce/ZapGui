using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Win32;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Services;

internal sealed class Automation : IDisposable
{
    internal static Automation? Instance { get; private set; }
    internal AutomationSettings Settings { get; private set; } = new();
    internal string Warning { get; private set; } = "";
    private readonly Window _window;
    private readonly WindowTray _tray;
    private readonly HomeViewModel _home;
    private readonly IntPtr _handle;
    private const int Base = 0x3210;
    private bool _disposed;
    private int _revision;

    [DllImport("user32.dll",SetLastError=true)]
    private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd,int id);

    internal Automation(Window window,WindowTray tray,HomeViewModel home,Task scan)
    {
        _window=window;
        _tray=tray;
        _home=home;
        _handle=window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (_handle==IntPtr.Zero) throw new InvalidOperationException();
        Win32Properties.AddWndProcHookCallback(window, Handle);
        Instance=this;
        try { Settings=AutomationSettings.Load(); }
        catch { Warning="Не удалось загрузить автоматизацию. Проверьте настройки."; }
        try { Bind(Settings); }
        catch(Exception ex) { Warning=ex.Message; }
        _tray.RefreshIcon();
        if (Warning.Length>0) home.Toast.Show("Автоматизация",Warning,warning:true);
        Dispatcher.UIThread.Post(()=>_ = StartAsync(scan));
    }

    private async Task StartAsync(Task scan)
    {
        if (_disposed) return;
        var cfg=Settings;
        if (cfg.StartHidden) _tray.Hide();
        if (!cfg.StartSession) return;
        int revision=_revision;
        try
        {
            await Task.WhenAll(scan,Task.Delay(cfg.Delay*1000));
            if (_disposed || revision!=_revision || _home.Sessions!="0" || _home.IsBusy || _home.IsRunning) return;
            if (!_home.CanToggle || _home.Installation.Catalog is not { } build ||
                !ConfigurationHistory.IsSaved(build,_home.Configuration))
            {
                _tray.Show();
                _home.Toast.Show("Автозапуск пропущен","Проверьте сборку и запустите конфигурацию вручную.",warning:true);
                return;
            }
            _tray.RequestStartup(cfg.StartHidden && !_window.IsVisible);
        }
        catch (Exception)
        {
            if (!_disposed) _home.Toast.Show("Автозапуск пропущен","Проверьте настройки запуска.",warning:true);
        }
    }

    private IntPtr Handle(IntPtr hwnd,uint msg,IntPtr w,IntPtr l,ref bool handled)
    {
        if(msg!=0x0312) return IntPtr.Zero;
        int index=(int)w-Base;
        if (!_disposed && index is >=0 and <4)
        {
            handled=true;
            Dispatcher.UIThread.Post(()=>
            {
                if (_disposed || !Settings.Keys) return;
                _revision++;
                _tray.AutomationAction(index);
            });
        }
        return IntPtr.Zero;
    }

    private void Clear()
    {
        for(int i=0;i<4;i++) UnregisterHotKey(_handle,Base+i);
    }

    private void Bind(AutomationSettings cfg)
    {
        if (!cfg.Keys) return;
        var codes=cfg.Validate();
        for(int i=0;i<codes.Length;i++)
        {
            var (mods,key)=codes[i];
            if (key==0 || RegisterHotKey(_handle,Base+i,mods|0x4000,key)) continue;
            Clear();
            throw new InvalidOperationException("Сочетание "+cfg.Shortcuts[i]+" занято или недоступно.");
        }
    }

    private static void Startup(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (!enabled) { key.DeleteValue("ZapGui",false); return; }
        var exe=Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || Path.GetFileName(exe).Equals("dotnet.exe",StringComparison.OrdinalIgnoreCase)
            || exe.Length>245) throw new InvalidOperationException("Для автозапуска нужен установленный или распакованный EXE по короткому пути.");
        key.SetValue("ZapGui","\""+exe+"\" --startup",RegistryValueKind.String);
    }

    internal string Apply(AutomationSettings next)
    {
        next.Validate();
        bool changeStartup=next.StartWindows || Settings.StartWindows;
        Clear();
        try
        {
            Bind(next);
            if (changeStartup) Startup(next.StartWindows);
            try { next.Save(); }
            catch { if (changeStartup) Startup(Settings.StartWindows); throw; }
        }
        catch
        {
            Clear();
            try { Bind(Settings); } catch (Exception ex) { Warning=ex.Message; }
            throw;
        }
        Settings=next;
        _revision++;
        Warning="";
        _tray.RefreshIcon();
        return "Настройки сохранены";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed=true;
        Clear();
        Win32Properties.RemoveWndProcHookCallback(_window,Handle);
        Instance=null;
    }
}
