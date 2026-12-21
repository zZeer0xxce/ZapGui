using System;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using ZapGui.Desktop.Views;

namespace ZapGui.Desktop.Services;

internal sealed class ConfirmationApp : Application
{
    private static Action<LaunchConfirmation>? _prepare;
    private static LaunchConfirmation? _dialog;

    public ConfirmationApp() { }

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        AccentPalette.Load();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new LaunchConfirmation();
            _prepare?.Invoke(window);
            _dialog = window;
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    internal static bool Ask(string folder, string config, Process parent, EventWaitHandle stop)
    {
        _prepare = window => window.Prepare(folder, config, parent, stop);
        try
        {
            var result = AppBuilder.Configure<ConfirmationApp>()
                .UsePlatformDetect()
                .WithInterFont()
                .StartWithClassicDesktopLifetime(Array.Empty<string>());
            return result == 0 && _dialog?.Approved == true;
        }
        finally
        {
            _prepare = null;
            _dialog = null;
        }
    }
}
