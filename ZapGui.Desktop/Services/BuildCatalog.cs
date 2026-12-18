using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZapGui.Desktop.Services;

internal sealed record BuildCatalog(string Root, string Version, string Engine, string[] Names)
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZapGui", "installation.json");

    private sealed record Preferences(string Folder);

    public static BuildCatalog? Restore()
    {
        if (!File.Exists(SettingsFile))
            return null;
        var saved = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(SettingsFile));
        if (string.IsNullOrWhiteSpace(saved?.Folder) || !Path.IsPathFullyQualified(saved.Folder))
            throw new InvalidDataException("Путь в настройках повреждён. Выберите папку заново.");
        return Inspect(saved.Folder);
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        var temp = SettingsFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new Preferences(Root)));
            File.Move(temp, SettingsFile, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public static BuildCatalog Inspect(string folder)
    {
        var root = Path.GetFullPath(folder);
        if (!Directory.Exists(root))
            throw new InvalidDataException("Папка недоступна. Проверьте путь или выберите другую.");

        bool Has(string file) => new FileInfo(Path.Combine(root, file)) is { Exists: true, Length: > 0 };
        if (!Has("service.bat"))
            throw new InvalidDataException("Выберите распакованную папку, в которой лежит service.bat.");

        var bytes = new byte[8192];
        using var file = File.OpenRead(Path.Combine(root, "service.bat"));
        var count = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        var header = Encoding.UTF8.GetString(bytes, 0, count).TrimStart('\uFEFF');
        var match = Regex.Match(header,
            @"(?im)^[ \t]*@?set[ \t]+""?LOCAL_VERSION=(\d+\.\d+\.\d+)""?[ \t]*\r?$");
        if (!match.Success)
            throw new InvalidDataException("Не найдена версия LOCAL_VERSION в service.bat.");

        var version = match.Groups[1].Value;
        var engine = version.Split('.')[0] switch
        {
            "1" => "winws.exe",
            "2" => "winws2.exe",
            _ => throw new InvalidDataException($"Версия {version} пока не поддерживается.")
        };

        string[] required = { "bin/" + engine, "bin/cygwin1.dll", "bin/WinDivert.dll", "bin/WinDivert64.sys" };
        foreach (var name in required)
            if (!Has(name))
                throw new InvalidDataException($"Отсутствует или пустой файл {name}.");

        if (!Directory.Exists(Path.Combine(root, "utils")))
            throw new InvalidDataException("Нет папки utils.");
        if (!File.Exists(Path.Combine(root, "lists", "list-general.txt")))
            throw new InvalidDataException("Нет файла lists/list-general.txt.");
        if (engine == "winws2.exe" && (!Has("lua/zapret-lib.lua") || !Has("lua/zapret-antidpi.lua")))
            throw new InvalidDataException("Для второй версии нужны lua/zapret-lib.lua и lua/zapret-antidpi.lua.");

        var names = new DirectoryInfo(root).EnumerateFiles("*.bat", SearchOption.TopDirectoryOnly)
            .Where(f => Regex.IsMatch(f.Name, @"^general( \([^()]+\))?\.bat$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .Where(f => f.Length > 0)
            .Select(f => Path.GetFileNameWithoutExtension(f.Name))
            .OrderBy(n => n.Length == 7 ? 0 : 1)
            .ThenBy(n => Regex.Replace(n, @"\d+", m => m.Value.PadLeft(10, '0')), StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (names.Length == 0)
            throw new InvalidDataException("В корне нет непустых конфигураций general*.bat.");
        return new BuildCatalog(root, version, engine, names);
    }
}
