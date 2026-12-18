using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ZapGui.Desktop.Services;

internal sealed class ConfigurationProfiles
{
    private static string Location(BuildCatalog build)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(build.Root)).ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "\n" + build.Version)));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZapGui", "profiles", key + ".json");
    }


    internal sealed record Entry(string Alias, long Count, DateTimeOffset[] Recent);
    private Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private string? _path;
    public bool Available => _path != null;

    public bool Load(BuildCatalog? build)
    {
        _entries.Clear();
        _path = null;
        if (build == null) return true;
        try
        {
            var path = Location(build);
            if (File.Exists(path))
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(path))
                    ?? throw new JsonException();
                if (saved.Values.Any(x => x == null || x.Alias == null || x.Recent == null ||
                    x.Count < 0 || x.Alias.Length > 40 || x.Recent.Length > 10)) return false;
                _entries = new(saved, StringComparer.OrdinalIgnoreCase);
            }
            _path = path;
            return true;
        }
        catch (Exception) { return false; }
    }

    public Entry Get(string name) => _entries.TryGetValue(name, out var e) ? e : new Entry("", 0, []);
    public string Label(string name) => Get(name).Alias is { Length: > 0 } alias ? alias : name;

    public bool Record(string name)
    {
        var item = Get(name);
        return Write(name, item with
        {
            Count = item.Count + 1,
            Recent = item.Recent.Prepend(DateTimeOffset.UtcNow).Take(10).ToArray()
        });
    }

    public bool Rename(string name, string alias) => Write(name, Get(name) with { Alias = alias });

    private bool Write(string name, Entry entry)
    {
        if (_path == null) return false;
        try
        {
            var next = new Dictionary<string, Entry>(_entries, StringComparer.OrdinalIgnoreCase) { [name] = entry };
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(next));
                File.Move(temp, _path, true);
                _entries = next;
                return true;
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
        catch (Exception) { return false; }
    }
}
