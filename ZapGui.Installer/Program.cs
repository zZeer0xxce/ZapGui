using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using System.Diagnostics;
using System.Security.Principal;

namespace ZapGui.Installer;
internal static class Program
{
    internal static bool Uninstall;
    [STAThread]
    static void Main(string[] args)
    {
        if(!OperatingSystem.IsWindows())return;
        Uninstall=args is ["--uninstall"];
        var source=Environment.ProcessPath!;
        var dir=Path.GetDirectoryName(source)!;
        var cache=Path.Combine(WinIntegration.Local,"ZapGui","SetupCache");
        Directory.CreateDirectory(cache);
        Deployment.Plain(cache);
        if(File.Exists(Path.Combine(dir,Deployment.Marker)))
        {
            string copy=Path.Combine(cache,"setup-"+Guid.NewGuid().ToString("N")+".exe");
            File.Copy(source,copy);
            Process.Start(new ProcessStartInfo(copy,Uninstall?"--uninstall":""){WorkingDirectory=cache,UseShellExecute=false});
            return;
        }
        using var id=WindowsIdentity.GetCurrent();
        using var gate=new Mutex(true,@"Local\ZapGui.Setup."+id.User!.Value,out bool first);
        if(!first)return;
        foreach(var old in Directory.EnumerateFiles(cache,"setup-*.exe"))
            if(!old.Equals(source,StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(Path.GetFileNameWithoutExtension(old)[6..],"N",out _))
                try{File.Delete(old);}catch{}
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}
public partial class App : Application
{
    public override void Initialize()=>AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)desktop.MainWindow=new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
