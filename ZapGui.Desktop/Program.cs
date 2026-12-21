using System;
using Avalonia;
using ReactiveUI.Avalonia;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop;

internal sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--zapgui-session")
            return SessionHost.Run(args);
        if (!OperatingSystem.IsWindows()) return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        using var instance = new DesktopInstance();
        if (!instance.IsFirst) return 0;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace()
            .UseReactiveUI();
    }
}
