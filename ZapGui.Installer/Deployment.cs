using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZapGui.Installer;

internal sealed record Installed(string Product,string Version,string[] Files);
internal sealed class Deployment(string destination)
{
    internal const string Desktop="ZapGui.Desktop.exe", Setup="ZapGui-Setup.exe", Marker=".zapgui-install.json";
    internal string Root {get;}=Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
    internal string Active=>Path.Combine(Root,"app");
    internal string Previous=>Path.Combine(Root,"previous");
    internal string Exe=>Path.Combine(Active,Desktop);
    internal string Manager=>Path.Combine(Active,Setup);

    internal static void Plain(string path)
    {
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Папки и файлы-ссылки не поддерживаются.");
    }

    internal static string Relative(string name)
    {
        if(name.Length is 0 or >180 || name.Split('/').Any(s=>s.Length==0 || s.EndsWith('.') || s.EndsWith(' ') ||
            s.Any(c=>c<32 || "<>:\"\\|?*".Contains(c)) ||
            Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase)))
            throw new InvalidDataException("Недопустимый путь в пакете.");
        return name;
    }
    private static IEnumerable<string> Walk(string dir)
    {
        Plain(dir);
        foreach(var p in Directory.EnumerateFileSystemEntries(dir))
        {
            Plain(p);
            if(Directory.Exists(p))
            {
                foreach(var f in Walk(p))yield return f;
            }
            else yield return p;
        }
    }

    internal static Installed Read(string dir)
    {
        Plain(dir);
        var path=Path.Combine(dir,Marker);
        if(!File.Exists(path))throw new IOException("В папке обнаружены посторонние файлы. Выберите пустую папку.");
        Plain(path);
        if(new FileInfo(path).Length>500000)throw new InvalidDataException();
        var state=JsonSerializer.Deserialize<Installed>(File.ReadAllBytes(path));
        if(state?.Product!="ZapGui.Desktop" || !Version.TryParse(state.Version,out _) ||
           state.Files is not {Length:>0 and <=4096} || !state.Files.Contains(Desktop) || !state.Files.Contains(Setup))
            throw new InvalidDataException("Папка не принадлежит установщику ZapGui.");
        return state;
    }

    private static void CheckOwned(string path)
    {
        var state=Read(path);
        var owned=new HashSet<string>(state.Files.Select(Relative),StringComparer.OrdinalIgnoreCase){Marker};
        foreach(var file in Walk(path))
            if(!owned.Contains(Path.GetRelativePath(path,file).Replace('\\','/')))
                throw new IOException("Найден посторонний файл. Переместите его из папки приложения: "+file);
    }

    internal void Validate()
    {
        if(Root==Path.GetPathRoot(Root) || Root.Length>170)throw new IOException("Выберите отдельную папку с более коротким путём.");
        for(var d=new DirectoryInfo(Root);d!=null;d=d.Parent)
            if(d.Exists)Plain(d.FullName);
        if(!Directory.Exists(Root))return;
        if(!Directory.Exists(Active) && Directory.EnumerateFileSystemEntries(Root).Any())
            throw new IOException("Нужна пустая папка или существующая установка ZapGui.");
        if(Directory.Exists(Active))CheckOwned(Active);
        if(Directory.Exists(Previous))CheckOwned(Previous);
    }

    internal static void Extract(Stream zip,string folder,string version,string hash,Action<int> progress,CancellationToken cancel)
    {
        if(Convert.ToHexString(SHA256.HashData(zip))!=hash.Trim())throw new InvalidDataException("SHA-256 пакета не совпадает.");
        zip.Position=0;
        using var pack=new ZipArchive(zip,ZipArchiveMode.Read,true);
        if(pack.Entries.Count is 0 or >4090)throw new InvalidDataException("Неверное количество файлов.");
        long total=0;
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Setup,Marker};
        foreach(var e in pack.Entries)
        {
            if(!seen.Add(Relative(e.FullName)) || e.Length>256L*1024*1024 || (total+=e.Length)>600L*1024*1024 ||
               ((e.ExternalAttributes>>16)&0xf000)==0xa000 || (e.ExternalAttributes&1024)!=0)
                throw new InvalidDataException("Недопустимая запись в архиве.");
        }
        foreach(var file in new[]{Desktop,"ZapGui.Desktop.dll","ZapGui.Desktop.deps.json","ZapGui.Desktop.runtimeconfig.json","coreclr.dll","e_sqlite3.dll","libSkiaSharp.dll"})
            if(pack.GetEntry(file) is not {Length:>0})throw new InvalidDataException("В пакете нет "+file);
        long written=0;
        int previous=-1;
        byte[] buffer=new byte[131072];
        foreach(var entry in pack.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            var path=Path.Combine(folder,entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input=entry.Open();
            using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
            int n;
            while((n=input.Read(buffer))>0)
            {
                cancel.ThrowIfCancellationRequested();
                if(output.Length+n>entry.Length)throw new InvalidDataException("Размер файла не совпадает.");
                output.Write(buffer,0,n);
                written+=n;
                int percent=(int)(written*100/total);
                if(percent!=previous){progress(percent);previous=percent;}
            }
            if(output.Length!=entry.Length)throw new InvalidDataException("Неполный файл.");
        }
        using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder,"ZapGui.Desktop.deps.json")));
        if(!doc.RootElement.GetProperty("libraries").TryGetProperty("ZapGui.Desktop/"+version,out _))
            throw new InvalidDataException("Версия пакета отличается от версии мастера.");
    }

    internal string Prepare(Stream zip,string version,string hash,string source,Action<int> progress,CancellationToken cancel)
    {
        Validate();
        Directory.CreateDirectory(Root);
        var path=Path.Combine(Root,"stage-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            Extract(zip,path,version,hash,progress,cancel);
            File.Copy(source,Path.Combine(path,Setup));
            var files=Walk(path).Select(f=>Path.GetRelativePath(path,f).Replace('\\','/')).ToArray();
            File.WriteAllBytes(Path.Combine(path,Marker),JsonSerializer.SerializeToUtf8Bytes(new Installed("ZapGui.Desktop",version,files)));
            return path;
        }
        catch {Directory.Delete(path,true);throw;}
    }

    internal void Activate(string staged,Action<string> register)
    {
        if(Path.GetDirectoryName(staged)!=Root || (staged!=Previous && !Path.GetFileName(staged).StartsWith("stage-")))throw new InvalidDataException();
        CheckOwned(staged);
        var candidate=Read(staged);
        if(candidate.Files.Any(f=>!File.Exists(Path.Combine(staged,f))))throw new IOException("В пакете отсутствуют файлы.");
        var saved=Path.Combine(Root,"retired-"+Guid.NewGuid().ToString("N"));
        var temp=Path.Combine(Root,"switch-"+Guid.NewGuid().ToString("N"));
        bool old=Directory.Exists(Active);
        bool repair=old && staged!=Previous && Read(Active).Version==candidate.Version;
        bool rotated=!repair && staged!=Previous && Directory.Exists(Previous);
        if(old)CheckOwned(Active);
        if(rotated)CheckOwned(Previous);
        if(rotated)Directory.Move(Previous,saved);
        try
        {
            if(old)Directory.Move(Active,temp);
            try
            {
                Directory.Move(staged,Active);
                try
                {
                    if(old && !repair)Directory.Move(temp,Previous);
                    try {register(candidate.Version);}
                    catch {if(old && !repair)Directory.Move(Previous,temp);throw;}
                }
                catch {Directory.Move(Active,staged);throw;}
            }
            catch {if(old)Directory.Move(temp,Active);throw;}
        }
        catch {if(rotated)Directory.Move(saved,Previous);throw;}
        if(rotated || repair)
        {
            var obsolete=repair?temp:saved;
            try{CheckOwned(obsolete);Directory.Delete(obsolete,true);}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        }
    }

    internal void Remove(Action unregister)
    {
        Validate();
        CheckOwned(Active);
        var retired=Path.Combine(Root,"remove-"+Guid.NewGuid().ToString("N"));
        Directory.Move(Active,retired);
        try{unregister();}
        catch{Directory.Move(retired,Active);throw;}
        if(Directory.Exists(Previous)){CheckOwned(Previous);Directory.Delete(Previous,true);}
        CheckOwned(retired);
        Directory.Delete(retired,true);
        if(!Directory.EnumerateFileSystemEntries(Root).Any())Directory.Delete(Root);
    }
}
