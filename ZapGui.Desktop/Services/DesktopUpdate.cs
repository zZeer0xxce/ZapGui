using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZapGui.Desktop.Services;

internal sealed record SetupRelease(string Version,string File,long Size,string Sha256);

internal static class DesktopUpdate
{
    internal static string Current => typeof(DesktopUpdate).Assembly.GetName().Version!.ToString(3);
    internal static bool Enabled => typeof(DesktopUpdate).Assembly.GetManifestResourceInfo("ZapGui.PublicKey")!=null;
    private static readonly HttpClient Client=new(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})
        { Timeout=TimeSpan.FromSeconds(45) };

    internal static SetupRelease Verify(byte[] manifest,byte[] signature,string pem,string expected,string current)
    {
        using var key=ECDsa.Create();
        key.ImportFromPem(pem);
        if (!key.VerifyData(manifest,signature,HashAlgorithmName.SHA256))
            throw new InvalidDataException("Подпись выпуска не подтверждена.");
        var info=JsonSerializer.Deserialize<SetupRelease>(manifest);
        if(info==null || info.File!="ZapGui-Setup.exe" || info.Version!=expected ||
           !Version.TryParse(expected,out var v) || v.Build<0 || v.Revision!=-1 || v<=Version.Parse(current) ||
           info.Size is <=0 or > 300_000_000 || info.Sha256?.Length!=64)
            throw new InvalidDataException("Не совпадают параметры выпуска.");
        return info;
    }

    private static async Task Fetch(string url,Stream output,long limit,CancellationToken token,Action<long>? report=null)
    {
        var address=new Uri(url);
        for(int i=0;i<5;i++)
        {
            if(address.Scheme!="https" || !address.IsDefaultPort || address.UserInfo!="" ||
                address.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new InvalidDataException("Неожиданный адрес обновления.");
            using var request=new HttpRequestMessage(HttpMethod.Get,address);
            request.Headers.UserAgent.ParseAdd("ZapGui/"+Current);
            using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is {} next)
            {address=new Uri(address,next);continue;}
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentLength>limit)throw new InvalidDataException("Размер превышен.");
            await using var input=await response.Content.ReadAsStreamAsync(token);
            var buffer=new byte[131072];
            long last=0;
            int n;
            while((n=await input.ReadAsync(buffer,token))!=0)
            {
                if(output.Length+n>limit)throw new InvalidDataException("Размер превышен.");
                await output.WriteAsync(buffer.AsMemory(0,n),token);
                if(output.Length-last>=65536 || output.Length==limit){last=output.Length;report?.Invoke(last);}
            }
            return;
        }
        throw new IOException("Слишком много перенаправлений.");
    }

    internal static async Task<string> Download(string version,Action<long,long?> progress,CancellationToken token)
    {
        using var key=typeof(DesktopUpdate).Assembly.GetManifestResourceStream("ZapGui.PublicKey")
            ??throw new InvalidOperationException("В этой сборке обновление доступно вручную.");
        using var reader=new StreamReader(key);
        if(!Version.TryParse(version,out var v)||v.ToString()!=version)throw new InvalidDataException();
        var url="https://github.com/zZeer0xxce/ZapGui/releases/download/v"+version+"/";
        using var json=new MemoryStream();
        using var signature=new MemoryStream();
        await Fetch(url+"update.json",json,8192,token);
        await Fetch(url+"update.json.sig",signature,128,token);
        var release=Verify(json.ToArray(),signature.ToArray(),reader.ReadToEnd(),version,Current);
        var dir=Directory.CreateTempSubdirectory("ZapGui-release-").FullName;
        var path=Path.Combine(dir,release.File);
        try
        {
            await using var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,131072,true);
            await Fetch(url+release.File,file,release.Size,token,n=>progress(n,release.Size));
            file.Position=0;
            if(file.Length!=release.Size || Convert.ToHexString(await SHA256.HashDataAsync(file,token))!=release.Sha256)
                throw new InvalidDataException("Контрольная сумма установщика не совпадает.");
            return path;
        }
        catch {try{File.Delete(path);Directory.Delete(dir);}catch{} throw;}
    }
}
