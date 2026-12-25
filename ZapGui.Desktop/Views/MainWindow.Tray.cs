using System;
using Avalonia.Controls;
using ZapGui.Desktop.Services;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class MainWindow
{
    private WindowTray? _windowTray;

    private void OnTrayWindowOpened(object? sender, EventArgs e)
    {
        if (_windowTray != null || Design.IsDesignMode || !OperatingSystem.IsWindows() ||
            DataContext is not MainWindowViewModel vm || vm.Home is not HomeViewModel home) return;
        AccentPalette.Load();
        StartAppearance(vm, home);
        InitCompact(vm);
        InitializeGuide(vm);
        DesktopInstance.Listen(this, () =>
        {
            if (_windowTray != null) _windowTray.Show();
            else
            {
                if (!IsVisible) Show();
                if (WindowState == Avalonia.Controls.WindowState.Minimized) WindowState = Avalonia.Controls.WindowState.Normal;
                Activate();
            }
        });
        Closed += (_, _) => home.CloseLedger();
        try
        {
            Closing += (_, args) =>
            {
                if (!home.TestingNow || args.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
                args.Cancel = true;
                ((TestingViewModel)vm.Testing).RequestCancel();
                home.Toast.Show("Сначала завершим проверку", "После восстановления состояния закройте окно ещё раз.");
            };
            _windowTray = new WindowTray(this, vm, home);
            Closed += (_, _) => _windowTray?.Dispose();
        }
        catch (Exception)
        {
            home.Log("trayError");
            home.Toast.Show("Трей недоступен", "Окно будет закрываться как обычно.", warning: true);
        }
    }
}
