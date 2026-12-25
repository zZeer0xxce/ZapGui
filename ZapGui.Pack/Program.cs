using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !Directory.Exists(Path.Combine(root.FullName,"ZapGui.Deployment"))) root=root.Parent;
if(root==null) throw new DirectoryNotFoundException();
Directory.SetCurrentDirectory(root.FullName);
var version = typeof(Program).Assembly.GetName().Version!.ToString(3);
var pub = Path.GetFullPath("ZapGui.Deployment/update-public.pem");
var priv = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZapGui.Signing","release.pem");
if(args is ["init"])
{
    if(File.Exists(pub)||File.Exists(priv))throw new IOException("Ключ уже существует. Замена отменена.");
    using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
    Directory.CreateDirectory(Path.GetDirectoryName(priv)!);
    using(var file=new FileStream(priv,FileMode.CreateNew,FileAccess.Write,FileShare.None))
    {
        if(!OperatingSystem.IsWindows()) File.SetUnixFileMode(priv,UnixFileMode.UserRead|UnixFileMode.UserWrite);
        using var writer=new StreamWriter(file);
        writer.Write(key.ExportPkcs8PrivateKeyPem());
    }
    File.WriteAllText(pub,key.ExportSubjectPublicKeyInfoPem());
    Console.WriteLine("Сделайте защищённую резервную копию закрытого ключа. Не публикуйте его: "+priv);
    return;
}
if(args is not (["build"] or ["preview"])) throw new ArgumentException("init / preview / build");
var signed=args[0]=="build";
using var signer=ECDsa.Create();
if(signed)
{
    if(!File.Exists(pub)||!File.Exists(priv))throw new IOException("Нужна пара ключей. Для первого выпуска выполните init.");
    signer.ImportFromPem(File.ReadAllText(priv));
    using var verify=ECDsa.Create();
    verify.ImportFromPem(File.ReadAllText(pub));
    if(!signer.ExportSubjectPublicKeyInfo().SequenceEqual(verify.ExportSubjectPublicKeyInfo()))throw new InvalidDataException("Ключи не совпадают.");
}
var dist=Path.GetFullPath("artifacts");
var temp=Path.Combine(dist,Guid.NewGuid().ToString("N"));
var app=Path.Combine(temp,"app");
var setup=Path.Combine(temp,"setup");
Directory.CreateDirectory(temp);
void Run(params string[] arguments)
{
    var psi=new ProcessStartInfo("dotnet"){UseShellExecute=false};
    foreach(var a in arguments)psi.ArgumentList.Add(a);
    using var process=Process.Start(psi)!;
    process.WaitForExit();
    if(process.ExitCode!=0)throw new Exception("Сборка остановлена: "+arguments[0]);
}
void Publish(string project,string path,bool single) => Run("publish",project,"-c","Release","-r","win-x64","--self-contained","true",
    "-p:PublishTrimmed=false","-p:RuntimeFrameworkVersion=10.0.16","-p:UsedAvaloniaProducts=","-p:PublishSingleFile="+single.ToString().ToLowerInvariant(),"-o",path);
string Digest(string name)
{
    using var stream=File.OpenRead(name);
    return Convert.ToHexString(SHA256.HashData(stream));
}
try
{
    Run("run","--project","Checks","-c","Release");
    Publish("ZapGui.Desktop",app,false);
    if(!File.Exists(Path.Combine(app,"ZapGui.Desktop.exe")))throw new FileNotFoundException();
    var zip=Path.Combine(dist,$"ZapGui-v{version}-win-x64.zip");
    var packages=Environment.GetEnvironmentVariable("NUGET_PACKAGES")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".nuget","packages");
    using(var deps=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(app,"ZapGui.Desktop.deps.json"))))
    {
        var libs=deps.RootElement.GetProperty("libraries");
        if(!libs.TryGetProperty("ZapGui.Desktop/"+version,out _))throw new InvalidDataException("Версия приложения не совпадает.");
        foreach(var package in libs.EnumerateObject())
        {
            var folder=Path.Combine(packages,package.Name.ToLowerInvariant());
            if(!Directory.Exists(folder))continue;
            foreach(var file in Directory.GetFiles(folder).Where(p=>Path.GetFileName(p).ToLowerInvariant().StartsWith("license")||Path.GetFileName(p).ToLowerInvariant().Contains("notice")))
            {
                var dest=Directory.CreateDirectory(Path.Combine(app,"Notices",package.Name.Split('/')[0]));
                File.Copy(file,Path.Combine(dest.FullName,Path.GetFileName(file)),true);
            }
        }
    }
    foreach(var license in new[]{"LICENSE","LICENSE.txt","LICENSE.md"})
        if(File.Exists(license)){File.Copy(license,Path.Combine(app,"LICENSE.txt"),true);break;}
    if(File.Exists("THIRD-PARTY-NOTICES.txt"))File.Copy("THIRD-PARTY-NOTICES.txt",Path.Combine(app,"THIRD-PARTY-NOTICES.txt"),true);
    if(signed)
    {
        var assembly=System.Reflection.Assembly.Load(File.ReadAllBytes(Path.Combine(app,"ZapGui.Desktop.dll")));
        using var resource=assembly.GetManifestResourceStream("ZapGui.PublicKey")??throw new InvalidDataException("Нет открытого ключа в приложении.");
        using var reader=new StreamReader(resource);
        using var embedded=ECDsa.Create();
        embedded.ImportFromPem(reader.ReadToEnd());
        if(!embedded.ExportSubjectPublicKeyInfo().SequenceEqual(signer.ExportSubjectPublicKeyInfo()))
            throw new InvalidDataException("В приложение встроен другой ключ.");
    }
    foreach(var pdb in Directory.GetFiles(app,"*.pdb",SearchOption.AllDirectories)) File.Delete(pdb);
    ZipFile.CreateFromDirectory(app,Path.Combine(temp,"app.zip"),CompressionLevel.Optimal,false);
    File.Move(Path.Combine(temp,"app.zip"),zip,true);
    File.WriteAllText(zip+".sha256",Digest(zip));
    Run("run","--project","SetupChecks","-c","Release","--",zip,version);
    Publish("ZapGui.Installer",setup,true);
    var outDir=Directory.CreateDirectory(Path.Combine(dist,signed?"release":"preview",version)).FullName;
    var fileName="ZapGui-Setup.exe";
    var exe=Path.Combine(outDir,fileName);
    File.Copy(Path.Combine(setup,fileName),exe,true);
    File.Copy(zip,Path.Combine(outDir,Path.GetFileName(zip)),true);
    var manifest=JsonSerializer.SerializeToUtf8Bytes(new {Version=version,File=fileName,Size=new FileInfo(exe).Length,Sha256=Digest(exe)});
    if(signed)
    {
        File.WriteAllBytes(Path.Combine(outDir,"update.json"),manifest);
        var signature=signer.SignData(manifest,HashAlgorithmName.SHA256);
        using var publicKey=ECDsa.Create();
        publicKey.ImportFromPem(File.ReadAllText(pub));
        if(!publicKey.VerifyData(manifest,signature,HashAlgorithmName.SHA256))throw new InvalidDataException("Ошибка проверки подписи выпуска.");
        File.WriteAllBytes(Path.Combine(outDir,"update.json.sig"),signature);
    }
    Console.WriteLine(outDir);
}
finally {Directory.Delete(temp,true);}
