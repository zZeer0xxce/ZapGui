using System;
using System.IO;
using System.Text.Json;

namespace ZapGui.Desktop.Services;

internal sealed record WorkspacePrefs(bool Pin=false, double Alpha=1, int? X=null, int? Y=null)
{
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZapGui");
    internal static WorkspacePrefs Current=Read("mini",Read("workspace",new WorkspacePrefs()));
    internal static T Read<T>(string name,T fallback)
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Root,name+".json"))) ?? fallback; }
        catch { return fallback; }
    }
    internal static void Write<T>(string name,T value)
    {
        Directory.CreateDirectory(Root);
        var path=Path.Combine(Root,name+".json");
        var tmp=path+".tmp";
        File.WriteAllText(tmp,JsonSerializer.Serialize(value));
        File.Move(tmp,path,true);
    }
    internal void Save()
    {
        Write("mini",this);
        Current=this;
    }
}
