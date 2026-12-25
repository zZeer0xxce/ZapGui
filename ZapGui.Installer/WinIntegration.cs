using Microsoft.Win32;
using System.Security.Principal;
using ZapGui.Desktop.Services;
using static System.Environment;

namespace ZapGui.Installer;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class WinIntegration(Deployment d)
{
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static string Local => GetFolderPath(SpecialFolder.LocalApplicationData);
    internal static string Default => Path.Combine(Local,"Programs","ZapGui");
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZapGui";
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static string? Existing()
    {
        using var reg=Registry.CurrentUser.OpenSubKey(Key);
        if(reg?.GetValue("InstallLocation") is string path && Path.IsPathFullyQualified(path)
            && File.Exists(Path.Combine(path,"app",Deployment.Marker)))return path;
        return null;
    }
    internal static void CheckClosed()
    {
        using var id=WindowsIdentity.GetCurrent();
        if(Mutex.TryOpenExisting(@"Local\ZapGui.Desktop."+id.User!.Value+".Owner",out var handle))
        {
            handle.Dispose();
            throw new IOException("Закройте ZapGui через меню в трее и повторите попытку.");
        }
    }
    internal void Validate()
    {
        CheckClosed();
        var data=Path.Combine(Local,"ZapGui");
        if(d.Root.Equals(data,StringComparison.OrdinalIgnoreCase) || d.Root.StartsWith(data+"\\",StringComparison.OrdinalIgnoreCase)
           || d.Root.StartsWith("\\\\") || new DriveInfo(Path.GetPathRoot(d.Root)!).DriveType!=DriveType.Fixed)
            throw new IOException("Выберите отдельную папку на локальном диске вне папки данных ZapGui.");
        d.Validate();
    }
    private static string Shortcut(bool desktop)=>Path.Combine(GetFolderPath(desktop?SpecialFolder.DesktopDirectory:SpecialFolder.Programs),"ZapGui.lnk");
    private static dynamic Link(string path)
    {
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
        return shell.CreateShortcut(path);
    }
    internal bool Own(bool desktop)
    {
        var path=Shortcut(desktop);
        if(!File.Exists(path))return false;
        Deployment.Plain(path);
        return string.Equals((string)Link(path).TargetPath,d.Exe,StringComparison.OrdinalIgnoreCase);
    }
    private readonly Stack<Action> undo=new();
    private void SetLink(bool desktop,bool create)
    {
        var path=Shortcut(desktop);
        if(File.Exists(path))
        {
            if(!Own(desktop) || create)return;
            var bytes=File.ReadAllBytes(path);
            File.Delete(path);
            undo.Push(()=>File.WriteAllBytes(path,bytes));
        }
        else if(create)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            dynamic link=Link(path);
            link.TargetPath=d.Exe;
            link.WorkingDirectory=d.Active;
            link.IconLocation=d.Exe+",0";
            link.Description="ZapGui";
            link.Save();
            undo.Push(()=>File.Delete(path));
        }
    }
    void Set(string key,string name,object? value)
    {
        using var k=Registry.CurrentUser.CreateSubKey(key);
        var old=k.GetValue(name);
        undo.Push(()=>{
            using var back=Registry.CurrentUser.CreateSubKey(key);
            if(old==null)back.DeleteValue(name,false);
            else back.SetValue(name,old);
        });
        if(value==null)k.DeleteValue(name,false);
        else k.SetValue(name,value);
    }
    internal void Apply(string? version,bool desktop,bool menu,bool auto,BuildCatalog? build)
    {
        bool remove=version==null;
        try
        {
            SetLink(true,!remove && desktop);
            SetLink(false,!remove && menu);
            using(var run=Registry.CurrentUser.OpenSubKey(Run))
            {
                var command="\""+d.Exe+"\" --startup";
                bool ours=string.Equals(run?.GetValue("ZapGui") as string,command,StringComparison.OrdinalIgnoreCase);
                if(!remove && auto || ours)Set(Run,"ZapGui",!remove && auto?command:null);
            }
            if(remove)
            {
                if(string.Equals(ExistingLocation(),d.Root,StringComparison.OrdinalIgnoreCase))
                    Registry.CurrentUser.DeleteSubKey(Key,false);
            }
            else
            {
                Set(Key,"DisplayName","ZapGui");
                Set(Key,"DisplayVersion",version);
                Set(Key,"Publisher","zZeer0xxce");
                Set(Key,"DisplayIcon",d.Exe);
                Set(Key,"InstallLocation",d.Root);
                Set(Key,"UninstallString","\""+d.Manager+"\" --uninstall");
                Set(Key,"ModifyPath","\""+d.Manager+"\"");
                var before=AutomationSettings.Load();
                if(before.StartWindows!=auto)
                {
                    (before with {StartWindows=auto}).Save();
                    undo.Push(before.Save);
                }
                build?.Save();
            }
            undo.Clear();
        }
        catch
        {
            while(undo.TryPop(out var action))try{action();}catch{}
            throw;
        }
    }
    static string? ExistingLocation()
    {
        using var reg=Registry.CurrentUser.OpenSubKey(Key);
        return reg?.GetValue("InstallLocation") as string;
    }
}
