using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZapGui.Desktop.Services;

internal static class ProbeService
{
    internal static readonly string[] Hosts = ["www.youtube.com", "discord.com", "example.com"];

    internal static async Task<int> Measure(string host, CancellationToken token)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://" + host + "/");
        request.Headers.UserAgent.ParseAdd("ZapGui/"+typeof(ProbeService).Assembly.GetName().Version!.ToString(3));
        var watch = Stopwatch.StartNew();
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            return response.IsSuccessStatusCode ? (int)watch.ElapsedMilliseconds : -(int)response.StatusCode;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return -2; }
        catch (HttpRequestException ex)
        {
            return ex.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => -3,
                HttpRequestError.SecureConnectionError => -4,
                HttpRequestError.ConnectionError => -5,
                HttpRequestError.ProxyTunnelError => -6,
                HttpRequestError.ResponseEnded => -7,
                _ => -1
            };
        }
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static string Network()
    {
        try
        {
            var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses.Select(g => n.Id + "/" + g.Address))
                .Order(StringComparer.Ordinal);
            var id = string.Join("|", interfaces);
            return id.Length == 0 ? "" : Hash(id);
        }
        catch (Exception) { return ""; }
    }

    internal static string Key(BuildCatalog? build, string profile)
    {
        if (build == null || profile.Length == 0) return "";
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(build.Root)).ToUpperInvariant();
        try
        {
            var fingerprint = new ServiceOptions(build.Root, build.Version).Fingerprint();
            return Hash("https-get-yt-discord-control-v2|" + folder + "|" + build.Version + "|" + profile + "|" + fingerprint);
        }
        catch (Exception) { return ""; }
    }

    private static string FileName(string key) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapGui", "tests", key + ".json");

    internal static ProbeScore[] Load(string key)
    {
        if (key == "" || !File.Exists(FileName(key))) return [];
        var rows = JsonSerializer.Deserialize<ProbeScore[]>(File.ReadAllText(FileName(key))) ?? [];
        return ProbeScore.Rank(rows.Where(r => r != null && !string.IsNullOrEmpty(r.Name)
            && r.Samples is { Length: ProbeScore.Total } && r.Samples.All(x => x >= -999)));
    }

    internal static void Save(string key, ProbeScore[] scores)
    {
        if (key == "") return;
        var path = FileName(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(scores));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
