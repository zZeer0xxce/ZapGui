using System;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using ZapGui.Desktop.Views;
using Avalonia.Threading;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Services;

internal sealed class WindowTray : IDisposable
{
    private readonly Window _window;
    private readonly MainWindowViewModel _main;
    private readonly HomeViewModel _home;
    private readonly InstallationViewModel _settings;
    private TrayIcon? _icon;
    private WindowsTrayIcon? _custom;
    private VoidTrayMenu? _panel;
    private Automation? _automation;
    private (int Theme,int State)? _lastIcon;
    private bool Available => _custom != null || _icon?.IsVisible == true;
    private readonly NativeMenuItem _status = new("ZapGui") { IsEnabled = false };
    private readonly NativeMenuItem _selection = new("Конфигурация");
    private readonly NativeMenuItem _power;
    private readonly NativeMenuItem _restart;
    private readonly NativeMenuItem _hide;
    private readonly NativeMenuItem _exit;
    private bool _exiting;
    private bool _disposed;
    private WindowState _restoreState = WindowState.Normal;

    internal WindowTray(Window window, MainWindowViewModel main, HomeViewModel home)
    {
        _window = window;
        _main = main;
        _home = home;
        _settings = home.Installation;
        _power = Item("Запустить", () => Run(_home.TogglePower, false));
        _restart = Item("Перезапустить", () => Run(_home.Restart, true));
        _hide = Item("Свернуть в трей", Hide);
        _exit = Item("Выйти из ZapGui", Exit);
        try
        {
            try
            {
                _custom = new WindowsTrayIcon(window, Show, PresentPanel, UseStandardMenu);
                Refresh();
            }
            catch (Exception) { UseStandardMenu(); }
            if (_disposed) return;
            _window.Closing += Closing;
            _home.PropertyChanged += HomeChanged;
            _settings.PropertyChanged += SettingsChanged;
            _settings.HideRequested = Hide;
            _settings.CloseForSetup = () =>
            {
                if (_disposed || _exiting || _home.IsBusy || _home.IsRunning) return false;
                Exit();
                return true;
            };
            _settings.TrayReady = true;
            Appearance.Changed += RefreshIcon;
            try { _automation = new Automation(window,this,home,main.InitialScan); }
            catch (Exception) { home.Toast.Show("Автоматизация недоступна","Проверьте настройки запуска.",warning:true); }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void UseStandardMenu()
    {
        if (_disposed || _icon != null) return;
        _panel?.Close();
        _panel = null;
        _custom?.Dispose();
        _custom = null;
        try
        {
            CreateStandardIcon();
        }
        catch
        {
            ReleaseStandardIcon();
            Show();
            Dispose();
            _home.Log("trayError");
            _home.Toast.Show("Трей недоступен", "Окно будет закрываться как обычно.", warning: true);
            return;
        }
        Show();
        _home.Toast.Show("Используется стандартное меню", "Не удалось открыть панель Void.", warning: true);
    }

    private void CreateStandardIcon()
    {
        var icon = _window.Icon ?? throw new InvalidOperationException();
        var menu = new NativeMenu
        {
            _status,
            Item("Открыть ZapGui", Show),
            _hide,
            new NativeMenuItemSeparator(),
            _selection,
            _power,
            _restart,
            new NativeMenuItemSeparator(),
            Item("Настройки", () => Open(_main.Settings)),
            Item("Логи", () => Open(_main.Logs)),
            new NativeMenuItemSeparator(),
            _exit
        };
        _icon = new TrayIcon();
        _icon.Icon = icon;
        _icon.Menu = menu;
        _icon.Clicked += Clicked;
        RefreshChoices();
        Refresh();
        _icon.IsVisible = true;
    }

    private void ReleaseStandardIcon()
    {
        if (_icon == null) return;
        _icon.Clicked -= Clicked;
        _icon.Dispose();
        _icon = null;
    }

    private void PresentPanel(PixelPoint point)
    {
        if (_disposed || _exiting) return;
        try
        {
            if (_panel == null)
            {
                _panel = new VoidTrayMenu();
                _panel.Connect(_home, ExecutePanel);
                _panel.Closed += (_, _) => _panel = null;
            }
            Refresh();
            _panel.Present(point, _window);
        }
        catch (Exception) { UseStandardMenu(); }
    }

    private void ExecutePanel(string action)
    {
        if (_disposed || _exiting) return;
        switch (action)
        {
            case "open": Show(); break;
            case "hide": Hide(); break;
            case "power": Run(_home.TogglePower, false); break;
            case "restart": Run(_home.Restart, true); break;
            case "settings": Open(_main.Settings); break;
            case "logs": Open(_main.Logs); break;
            case "exit": Exit(); break;
        }
    }

    private NativeMenuItem Item(string header, Action action)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed && !_exiting) action();
        });
        return item;
    }

    private void Clicked(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Show);

    private void HomeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed) return;
        if (e.PropertyName is nameof(HomeViewModel.Options) or nameof(HomeViewModel.Configuration))
            RefreshChoices();
        if (e.PropertyName is nameof(HomeViewModel.Clock) or nameof(HomeViewModel.TimerLabel)) UpdateStatus();
        else if (e.PropertyName is nameof(HomeViewModel.Status) or nameof(HomeViewModel.CanSelect)
            or nameof(HomeViewModel.SelectedOption) or nameof(HomeViewModel.CanToggle))
            Refresh();
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_disposed && e.PropertyName is nameof(InstallationViewModel.ProcessStatus)
            or nameof(InstallationViewModel.ObservationOnly) or nameof(InstallationViewModel.CanEdit))
            Refresh();
    }

    private void RefreshChoices()
    {
        if (_icon == null) return;
        var menu = new NativeMenu();
        foreach (var option in _home.Options)
        {
            var caption = option.Label == option.FileName ? option.Label : option.Label + " · " + option.FileName;
            var prefix = option.FileName == _home.Configuration ? "✓  " : "";
            menu.Add(Item(prefix + caption.Replace("_", "__"), () =>
            {
                if (!_home.CanSelect || !_settings.CanEdit) return;
                _home.SelectedOption = option;
            }));
        }
        _selection.Menu = menu;
    }

    private void UpdateStatus()
    {
        var status = !_settings.Connected ? "Сборка не выбрана"
            : _settings.ObservationOnly ? "Наблюдение"
            : _home.IsRunning ? "Запущено · " + _home.Clock : _home.Status;
        if (_home.TimerActive) status = _home.TimerLabel + " · " + status;
        var label = _home.SelectedOption?.Label;
        var tip = "ZapGui · " + status;
        if (!string.IsNullOrEmpty(label) && !_settings.ObservationOnly && tip.Length + label.Length < 60)
            tip += " · " + label;
        if (_icon != null && _icon.ToolTipText != tip) _icon.ToolTipText = tip;
        _custom?.SetTip(tip);
        _panel?.UpdateState(status, _window.IsVisible);
        if (_status.Header != status) _status.Header = status;
    }

    internal void RequestStartup(bool hidden)
    {
        if (_disposed || _exiting || !_home.CanToggle || _home.IsRunning || _home.IsBusy) return;
        if (!hidden) Open(_main.Home);
        _home.TogglePower.Execute(null);
    }

    internal void AutomationAction(int index)
    {
        if (_disposed || _exiting || _home.IsBusy) return;
        if (index==2)
        {
            if (_window.IsVisible && _window.WindowState!=WindowState.Minimized) Hide();
            else Show();
            return;
        }
        ExecutePanel(index switch { 0=>"power",1=>"restart",_=>"logs" });
    }

    internal void RefreshIcon()
    {
        if (_disposed) return;
        var cfg = Automation.Instance?.Settings;
        int theme = cfg?.ThemeIcon == false ? 0 : Appearance.Current.Tone;
        int state = cfg?.StatusDot == false ? 0 : _home.IsBusy ? 2 : _home.IsRunning ? 1 :
            _home.HasNotice ? 3 : 4;
        if (_lastIcon == (theme,state)) return;
        try
        {
            var icon=ThemeIcon.Get(theme,state);
            _window.Icon=icon;
            if (_icon!=null) _icon.Icon=icon;
            _custom?.RefreshIcon();
            if (Application.Current is {} app)
            {
                var bolt = theme == 0 && Appearance.Current.Tone == ThemeColors.Frost ? "#7C37AD" : AccentPalette.Hex[theme];
                app.Resources["TitleBoltBrush"]=Avalonia.Media.Brush.Parse(bolt);
            }
            _lastIcon=(theme,state);
        }
        catch (Exception) { _home.Log("trayError"); }
    }

    private void Refresh()
    {
        if (_disposed) return;
        RefreshIcon();
        UpdateStatus();
        if (_icon == null) return;
        var ready = !_exiting && !_home.IsBusy;
        _power.Header = _home.IsRunning ? "Остановить" : "Запустить";
        _power.IsEnabled = ready && _home.CanToggle;
        _restart.IsEnabled = ready && _home.IsRunning;
        _selection.Header = "Конфигурация · " + (_home.SelectedOption?.Label ?? "не выбрана").Replace("_", "__");
        _selection.IsEnabled = ready && _home.CanSelect && _home.Options.Length > 0;
        _hide.IsEnabled = ready && _window.IsVisible;
        _exit.IsEnabled = ready;
    }

    private void Open(SectionViewModel section)
    {
        Show();
        if (_window is ZapGui.Desktop.Views.MainWindow main) main.Expand();
        if (!_home.IsBusy && section.Open.CanExecute(null)) section.Open.Execute(null);
    }

    internal void Show()
    {
        if (_disposed || _exiting) return;
        if (_panel?.IsVisible == true) _panel.Hide();
        var hidden = !_window.IsVisible;
        if (hidden) _window.Show();
        if (hidden || _window.WindowState == WindowState.Minimized) _window.WindowState = _restoreState;
        _window.Activate();
        if (hidden) _home.Log("trayShow");
        Refresh();
    }

    internal void Hide()
    {
        if (_disposed || _exiting || !_window.IsVisible || _home.IsBusy || !Available) return;
        _restoreState = _window.WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        _window.Hide();
        _home.Log("trayHide");
        Refresh();
    }

    private void Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_disposed || e.Cancel ||
            e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown
                or WindowCloseReason.OwnerWindowClosing) return;
        if (_exiting)
        {
            e.Cancel = _home.IsBusy;
            return;
        }
        if (!_settings.CloseToTray || !Available) return;
        e.Cancel = true;
        if (!_home.IsBusy) Dispatcher.UIThread.Post(Hide);
        else _home.Toast.Show("Операция выполняется", "Дождитесь завершения операции.");
    }

    private void Run(ICommand command, bool restart)
    {
        if (_home.IsBusy || !_home.CanToggle || (restart && !_home.IsRunning) || !command.CanExecute(null)) return;
        if (restart || !_home.IsRunning) Open(_main.Home);
        command.Execute(null);
    }

    private async void Exit()
    {
        if (_exiting || _disposed || _home.IsBusy) return;
        _exiting = true;
        Refresh();
        try
        {
            if (await _home.PrepareTrayExitAsync() && !_disposed)
            {
                _home.Log("trayExit");
                _window.Close();
            }
        }
        catch (Exception)
        {
            _home.Toast.Show("Не удалось выйти", "Проверьте состояние сессии.", warning: true);
        }
        finally
        {
            _exiting = false;
            if (!_disposed) Show();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Appearance.Changed -= RefreshIcon;
        _automation?.Dispose();
        _window.Closing -= Closing;
        _home.PropertyChanged -= HomeChanged;
        _settings.PropertyChanged -= SettingsChanged;
        _settings.HideRequested = null;
        _settings.CloseForSetup=null;
        _settings.TrayReady = false;
        _panel?.Close();
        _custom?.Dispose();
        _custom = null;
        ReleaseStandardIcon();
    }
}
