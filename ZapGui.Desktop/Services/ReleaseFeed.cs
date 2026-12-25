using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZapGui.Desktop.Services;

internal sealed record ReleaseInfo(string Version, string Notes, string Page, string? Download);
internal static class ReleaseFeed
{
    internal const string Source = "Flowseal/zapret-discord-youtube";
    internal const string Pinned = "2.0.0";
    private const string Digest = "D684DD566FF286A4C4FC5615E06455058859F01E98142E2853468A9509AC3D70";
    private const int Limit = 32*1024*1024;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
    { Timeout=TimeSpan.FromSeconds(60), MaxResponseContentBufferSize=Limit };

    internal static string Repo(string text)
    {
        var repo=text.Trim();
        if (!Regex.IsMatch(repo,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_][A-Za-z0-9_.-]{0,99}\z"))
            throw new InvalidDataException("Укажи GitHub-репозиторий в формате владелец/проект.");
        return repo;
    }

    private static async Task<byte[]> Get(string url, CancellationToken token,Action<long,long?>? progress=null)
    {
        var uri=new Uri(url);
        for (int i=0;i<4;i++)
        {
            if (uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="" ||
                uri.Host is not ("api.github.com" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new InvalidDataException("Неожиданный адрес загрузки.");
            using var request=new HttpRequestMessage(HttpMethod.Get,uri);
            request.Headers.UserAgent.ParseAdd("ZapGui/"+typeof(ReleaseFeed).Assembly.GetName().Version!.ToString(3));
            using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location)
            { uri=new Uri(uri,location); continue; }
            if ((int)response.StatusCode==404) throw new InvalidDataException("Публичный стабильный выпуск не найден.");
            response.EnsureSuccessStatusCode();
            var length=response.Content.Headers.ContentLength;
            if(length>Limit)throw new InvalidDataException("Слишком большой файл.");
            await using var input=await response.Content.ReadAsStreamAsync(token);
            using var output=new MemoryStream();
            var buffer=new byte[65536];
            int n;
            while((n=await input.ReadAsync(buffer,token))>0)
            {
                if(output.Length+n>Limit)throw new InvalidDataException("Слишком большой файл.");
                output.Write(buffer,0,n);
                progress?.Invoke(output.Length,length);
            }
            return output.ToArray();
        }
        throw new InvalidDataException("Слишком много перенаправлений.");
    }

    private static string Failure(Exception e) => e switch
    {
        OperationCanceledException => "нет ответа за 12 секунд",
        HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } => "не удалось определить адрес DNS",
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => "ошибка TLS",
        HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError } => "не удалось установить соединение",
        JsonException => "ответ не содержит данных выпуска",
        _ => e.Message
    };

    internal static ReleaseInfo FromRedirect(string repository,Uri target)
    {
        var repo=Repo(repository);
        var prefix=$"/{repo}/releases/tag/";
        if (!target.IsAbsoluteUri || target.Scheme!="https" || target.Host!="github.com" ||
            !target.IsDefaultPort || target.UserInfo!="" || target.Query!="" || target.Fragment!="" ||
            !target.AbsolutePath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Неожиданный адрес страницы выпуска.");
        var tag=target.AbsolutePath[prefix.Length..];
        var version=tag.TrimStart('v','V');
        if (!Regex.IsMatch(tag,@"\A[vV]?[0-9]+(?:\.[0-9]+){1,3}\z") || !Version.TryParse(version,out _))
            throw new InvalidDataException("Не удалось определить версию выпуска.");
        var link=repo==Source && tag==Pinned
            ? $"https://github.com/{Source}/releases/download/{Pinned}/zapret-discord-youtube-{Pinned}.zip" : null;
        return new(version,"Версия получена со страницы GitHub Releases.",target.AbsoluteUri,link);
    }

    internal static async Task<ReleaseInfo> Latest(string repository,CancellationToken token,Action<string>? progress=null)
    {
        var repo=Repo(repository);
        string error;
        using (var first=CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            first.CancelAfter(TimeSpan.FromSeconds(12));
            try
            {
                progress?.Invoke("Запрашиваем версию на api.github.com…");
                var bytes=await Get($"https://api.github.com/repos/{repo}/releases/latest",first.Token);
                token.ThrowIfCancellationRequested();
                return Parse(repo,bytes);
            }
            catch(Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException)
            {
                token.ThrowIfCancellationRequested();
                error="api.github.com — "+Failure(e);
            }
        }
        token.ThrowIfCancellationRequested();
        progress?.Invoke(error+". Проверяем github.com…");
        using var second=CancellationTokenSource.CreateLinkedTokenSource(token);
        second.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,$"https://github.com/{repo}/releases/latest");
            request.Headers.UserAgent.ParseAdd("ZapGui/"+typeof(ReleaseFeed).Assembly.GetName().Version!.ToString(3));
            using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,second.Token);
            token.ThrowIfCancellationRequested();
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location)
            {
                var release=FromRedirect(repo,new Uri(request.RequestUri!,location));
                return release with { Notes=release.Notes+" "+error+"." };
            }
            throw new InvalidDataException($"HTTP {(int)response.StatusCode}, нет ссылки на стабильный выпуск");
        }
        catch(Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidDataException)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException(error+". github.com — "+Failure(e)+".",e);
        }
    }

    private static ReleaseInfo Parse(string repo,byte[] bytes)
    {
        using var doc=JsonDocument.Parse(bytes);
        var data=doc.RootElement;
        var tag=data.GetProperty("tag_name").GetString()??"";
        var version=tag.TrimStart('v','V');
        if (!Version.TryParse(version,out _) || data.GetProperty("draft").GetBoolean() || data.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException("Неподдерживаемый формат выпуска.");
        var page=$"https://github.com/{repo}/releases/tag/{Uri.EscapeDataString(tag)}";
        var notes=data.GetProperty("body").GetString()??"";
        string? download=null;
        if (repo==Source && tag==Pinned)
        {
            var url=$"https://github.com/{Source}/releases/download/{Pinned}/zapret-discord-youtube-{Pinned}.zip";
            foreach (var item in data.GetProperty("assets").EnumerateArray())
                if (item.GetProperty("browser_download_url").GetString()==url &&
                    item.TryGetProperty("digest",out var digest) &&
                    string.Equals(digest.GetString(),"sha256:"+Digest,StringComparison.OrdinalIgnoreCase)) download=url;
        }
        return new(version,notes.Length>8000?notes[..8000]+"…":notes,page,download);
    }

    internal static void Verify(byte[] bytes)
    {
        if (Convert.ToHexString(SHA256.HashData(bytes))!=Digest)
            throw new InvalidDataException("SHA-256 архива не совпадает. Распаковка отменена.");
    }

    internal static void Extract(byte[] bytes,string dest,CancellationToken token)
    {
        using var archive=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
        if (archive.Entries.Count is 0 or > 2048) throw new InvalidDataException("Недопустимое число файлов.");
        long total=0;
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            var name=entry.FullName.Replace('\\','/');
            var parts=name.TrimEnd('/').Split('/');
            if (name.Length>240 || parts.Any(p=>p.Length==0 || p.EndsWith('.') || p.EndsWith(' ') ||
                p.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || p.Contains(':') ||
                Regex.IsMatch(p,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase)) ||
                ((entry.ExternalAttributes>>16)&0xf000)==0xa000 || (entry.ExternalAttributes&1024)!=0)
                throw new InvalidDataException("Недопустимый путь внутри архива.");
            var path=Path.Combine(dest,Path.Combine(parts));
            if (name.EndsWith('/')) { Directory.CreateDirectory(path); continue; }
            if (entry.Length>Limit || (total+=entry.Length)>128L*1024*1024) throw new InvalidDataException("Превышен размер распаковки.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input=entry.Open();
            using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
            var buffer=new byte[32768];
            int count;
            while ((count=input.Read(buffer))>0)
            {
                token.ThrowIfCancellationRequested();
                if (output.Length+count>entry.Length) throw new InvalidDataException("Некорректная длина файла.");
                output.Write(buffer,0,count);
            }
            if (output.Length!=entry.Length) throw new InvalidDataException("Неполный файл.");
        }
    }

    internal static async Task<byte[]> Download(string url,CancellationToken token,Action<long,long?>? progress=null)
    {
        var bytes=await Get(url,token,progress);
        Verify(bytes);
        return bytes;
    }
}
