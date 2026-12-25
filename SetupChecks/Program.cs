using ZapGui.Installer;
using ZapGui.Desktop.Services;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Text.Json;

var scratch=Directory.CreateTempSubdirectory("zapgui-test-").FullName;
var d=new Deployment(Path.Combine(scratch,"Программа"));
var source=Path.Combine(scratch,"fake.exe");
File.WriteAllText(source,"test");
int count=0;
void Pass(bool ok,string name)
{
    if(!ok)throw new Exception(name);
    Console.WriteLine($"PASS setup {++count} {name}");
}
void Reject(Action act,string name)
{
    try{act();}
    catch(Exception e)when(e is IOException or InvalidDataException or OperationCanceledException){Pass(true,name);return;}
    throw new Exception(name);
}
string Stage(string v,CancellationToken cancel=default,string? bad=null)
{
    using var data=new MemoryStream();
    using(var z=new ZipArchive(data,ZipArchiveMode.Create,true))
    {
        foreach(var f in new[]{Deployment.Desktop,"ZapGui.Desktop.dll","ZapGui.Desktop.runtimeconfig.json","coreclr.dll","e_sqlite3.dll","libSkiaSharp.dll","ZapGui.Desktop.deps.json",bad}.OfType<string>())
        {
            using var w=new StreamWriter(z.CreateEntry(f).Open());
            w.Write(f.EndsWith("deps.json")?"{\"libraries\":{\"ZapGui.Desktop/"+v+"\":{}}}":v);
        }
    }
    data.Position=0;
    return d.Prepare(data,v,Convert.ToHexString(SHA256.HashData(data.ToArray())),source,_=>{},cancel);
}
try
{
    if(args.Length==2)
    {
        using var zip=File.OpenRead(args[0]);
        int n=0;
        var stage=d.Prepare(zip,args[1],File.ReadAllText(args[0]+".sha256"),source,p=>n=p,default);
        d.Activate(stage,_=>{});
        Pass(n==100 && File.Exists(d.Exe) && Deployment.Read(d.Active).Version==args[1],"published Windows payload");
        d.Remove(()=>{});
    }
    foreach(var f in new[]{"../bad","nested/../bad","a:b","CON.exe","ZapGui-Setup.exe","CORECLR.dll","/test","bad\\name"})
        Reject(()=>Stage("1.0.0",default,f),"reject "+f);
    Reject(()=>Stage("1.0.0",new CancellationToken(true)),"cancel");
    Reject(()=>d.Prepare(new MemoryStream(),"1.0.0","bad",source,_=>{},default),"checksum");
    Pass(!Directory.EnumerateFileSystemEntries(d.Root).Any(),"stage cleanup");
    d.Activate(Stage("1.0.0"),_=>{});
    File.Delete(d.Exe);
    d.Activate(Stage("1.0.0"),_=>{});
    Pass(File.ReadAllText(d.Exe)=="1.0.0","repair");
    d.Activate(Stage("2.0.0"),_=>{});
    Pass(Deployment.Read(d.Previous).Version=="1.0.0","update");
    d.Activate(Stage("2.0.0"),_=>{});
    Pass(Deployment.Read(d.Previous).Version=="1.0.0","repair keeps rollback");
    var next=Stage("3.0.0");
    Reject(()=>d.Activate(next,_=>throw new IOException()),"registration failed");
    Pass(File.ReadAllText(d.Exe)=="2.0.0" && Deployment.Read(d.Previous).Version=="1.0.0","restore both versions");
    d.Activate(next,_=>{});
    d.Activate(d.Previous,_=>{});
    Pass(File.ReadAllText(d.Exe)=="2.0.0" && Deployment.Read(d.Previous).Version=="3.0.0","rollback");
    var foreign=Path.Combine(d.Active,"foreign");
    File.WriteAllText(foreign,"keep");
    Reject(()=>d.Remove(()=>{}),"protect extra files");
    File.Delete(foreign);
    Reject(()=>d.Remove(()=>throw new IOException()),"failed removal");
    Pass(File.Exists(d.Exe),"active after failed removal");
    File.WriteAllText(Path.Combine(d.Root,"keep"),"keep");
    d.Remove(()=>{});
    Pass(File.Exists(Path.Combine(d.Root,"keep")) && !Directory.Exists(d.Active) && !Directory.Exists(d.Previous),"remove");
    Reject(d.Validate,"foreign directory");
    using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var pub=key.ExportSubjectPublicKeyInfoPem();
    var msg=JsonSerializer.SerializeToUtf8Bytes(new SetupRelease("2.0.1",Deployment.Setup,100,new string('A',64)));
    var sig=key.SignData(msg,HashAlgorithmName.SHA256);
    Pass(DesktopUpdate.Verify(msg,sig,pub,"2.0.1","2.0.0").Size==100,"verify");
    Reject(()=>DesktopUpdate.Verify(msg,sig,pub,"2.0.1","2.0.1"),"replay");
    Reject(()=>DesktopUpdate.Verify(msg,sig,pub,"2.0.2","2.0.0"),"wrong version");
    msg[2]^=1;
    Reject(()=>DesktopUpdate.Verify(msg,sig,pub,"2.0.1","2.0.0"),"tampered manifest");
}
finally{Directory.Delete(scratch,true);}
