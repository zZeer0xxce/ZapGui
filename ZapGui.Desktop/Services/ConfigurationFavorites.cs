using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ZapGui.Desktop.Services;

internal static class ConfigurationFavorites
{
    private static string Location(BuildCatalog build)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(build.Root)).ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "\n" + build.Version)));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZapGui", "favorites", key + ".json");
    }

    public static HashSet<string> Load(BuildCatalog build)
    {
        var path = Location(build);
        var names = File.Exists(path)
            ? JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? throw new JsonException()
            : Array.Empty<string>();
        return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }

    public static void Save(BuildCatalog build, HashSet<string> names)
    {
        var path = Location(build);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(names));
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
