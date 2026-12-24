using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ZapGui.Desktop.Services;

internal static class ConfigurationHistory
{
    private sealed record Choice(string Name);

    private static string Location(BuildCatalog build)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(build.Root)).ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "\n" + build.Version)));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZapGui", "selections", key + ".json");
    }

    public static string Restore(BuildCatalog? build, out bool failed)
    {
        failed = false;
        if (build == null || build.Names.Length == 0) return "";
        try
        {
            var file = Location(build);
            if (!File.Exists(file)) return build.Names[0];
            var saved = JsonSerializer.Deserialize<Choice>(File.ReadAllText(file));
            if (string.IsNullOrWhiteSpace(saved?.Name))
                throw new JsonException("Повреждён файл выбора конфигурации.");
            return Array.Find(build.Names, name =>
                string.Equals(name, saved.Name, StringComparison.OrdinalIgnoreCase)) ?? build.Names[0];
        }
        catch (Exception ex)
        {
            Trace.TraceWarning(ex.Message);
            failed = true;
            return build.Names[0];
        }
    }

    internal static bool IsSaved(BuildCatalog build, string name)
    {
        try
        {
            var choice = JsonSerializer.Deserialize<Choice>(File.ReadAllText(Location(build)));
            return Array.IndexOf(build.Names, name) >= 0 && string.Equals(name,choice?.Name,StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; }
    }

    public static bool Save(BuildCatalog build, string name)
    {
        try
        {
            if (Array.IndexOf(build.Names, name) < 0) return false;
            var file = Location(build);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonSerializer.Serialize(new Choice(name)));
                File.Move(tmp, file, true);
                return true;
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning(ex.Message);
            return false;
        }
    }
}
