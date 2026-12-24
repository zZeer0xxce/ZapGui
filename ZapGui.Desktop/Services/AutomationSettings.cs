using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ZapGui.Desktop.Services;

internal sealed record AutomationSettings(bool StartWindows=false, bool StartHidden=false, bool StartSession=false,
    int Delay=5, bool Keys=false, string Toggle="Ctrl+Alt+Z", string Restart="Ctrl+Alt+R",
    string Window="Ctrl+Alt+H", string Journal="Ctrl+Alt+L", bool ThemeIcon=true, bool StatusDot=true)
{
    internal string[] Shortcuts => [Toggle,Restart,Window,Journal];

    internal (uint Mods,uint Key)[] Validate()
    {
        if (Delay is <0 or >300) throw new ArgumentException("Задержка от 0 до 300 секунд.");
        var map = new List<(uint,uint)>();
        foreach (var value in Shortcuts)
        {
            if (string.IsNullOrWhiteSpace(value)) { map.Add(default); continue; }
            var parts=value.ToUpperInvariant().Split('+',StringSplitOptions.TrimEntries);
            uint mods=0;
            for(int i=0;i<parts.Length-1;i++)
            {
                uint bit=parts[i] switch { "CTRL"=>2u,"ALT"=>1u,"SHIFT"=>4u,_=>0u };
                if (bit==0 || (mods&bit)!=0) throw new ArgumentException("Проверьте модификаторы Ctrl, Alt и Shift.");
                mods|=bit;
            }
            var key=parts[^1];
            if (mods==0 || key.Length!=1 || !char.IsAsciiLetterOrDigit(key[0]))
                throw new ArgumentException("Пример сочетания — Ctrl+Alt+Z. Используйте латинские буквы или цифры.");
            var pair=(mods,(uint)key[0]);
            if (map.Contains(pair)) throw new ArgumentException("Одно сочетание назначено дважды.");
            map.Add(pair);
        }
        return map.ToArray();
    }

    private static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZapGui","automation.json");
    internal static AutomationSettings Load()
    {
        if (!File.Exists(FileName)) return new();
        var result=JsonSerializer.Deserialize<AutomationSettings>(File.ReadAllText(FileName)) ?? throw new InvalidDataException();
        result.Validate();
        return result;
    }

    internal void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        string tmp=FileName+"."+Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tmp,JsonSerializer.Serialize(this));
            File.Move(tmp,FileName,true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
