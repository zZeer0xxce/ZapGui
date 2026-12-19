using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ZapGui.Desktop.Services;

internal sealed record FilterValues(string Game, string Tcp, string Udp, string Ip, bool Updates, string Youtube);

internal sealed class ServiceOptions
{
    private static readonly string[] Paths =
    [
        "utils/game_filter.enabled", "lists/ipset-all.txt.backup", "lists/ipset-all.txt",
        "utils/check_updates.enabled", "utils/youtube_ws.enabled"
    ];
    private const string Marker = "203.0.113.113/32";
    private const string DefaultRange = "1024-65535";
    private readonly byte[]?[] _files;
    internal string Root { get; }
    internal string Version { get; }
    internal FilterValues Values { get; }
    internal bool HasList => Values.Ip == "loaded" || IsList(_files[1]);

    private static string Text(byte[]? data) => data == null ? "" : Encoding.UTF8.GetString(data).TrimStart('\uFEFF').Trim();
    private static bool IsList(byte[]? data) => data is { Length: > 0 } && Text(data).Length > 0 &&
        !Text(data).Contains(Marker, StringComparison.Ordinal);

    internal static string Range(string value)
    {
        var raw = value.Replace(" ", "");
        if (raw.Length is 0 or > 240) throw new InvalidDataException("Введите от 1 до 240 символов в диапазоне портов.");
        foreach (var part in raw.Split(','))
        {
            if (!Regex.IsMatch(part, @"\A[1-9][0-9]{0,4}(-[1-9][0-9]{0,4})?\z"))
                throw new InvalidDataException("Пример диапазона портов — 1024-65535 или 443,5000-5100.");
            var ports = part.Split('-');
            if (int.Parse(ports[0]) > int.Parse(ports[^1]) || int.Parse(ports[^1]) > 65535)
                throw new InvalidDataException("Порты должны идти по возрастанию в пределах 1–65535.");
        }
        return raw;
    }

    private static FilterValues Validate(FilterValues value)
    {
        if (value.Game is not ("disabled" or "all" or "tcp" or "udp") ||
            value.Ip is not ("any" or "none" or "loaded") ||
            value.Youtube is not ("disabled" or "ws-fake" or "ws-disorder" or "ws-disorder2"))
            throw new InvalidDataException("Неизвестный режим. Проверьте настройки в service.bat.");
        return value with { Tcp = Range(value.Tcp), Udp = Range(value.Udp) };
    }

    private static void CheckPath(string file)
    {
        for (var dir = new FileInfo(file).Directory; dir != null; dir = dir.Parent)
            if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Не найдена папка или обнаружена ссылка.");
        try
        {
            if ((File.GetAttributes(file) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new IOException("Настройки должны быть обычными файлами.");
        }
        catch (FileNotFoundException) { }
    }

    private static byte[]? Read(string path)
    {
        CheckPath(path);
        var file = new FileInfo(path);
        if (!file.Exists) return null;
        if (file.Length > 8388608) throw new IOException("Файл настроек больше 8 МБ.");
        return File.ReadAllBytes(path);
    }

    private string At(int index) => Path.Combine(Root, Paths[index]);
    internal ServiceOptions(string root, string version)
    {
        Root = root;
        Version = version;
        if (version is not ("1.10.4" or "2.0.0"))
            throw new InvalidDataException("Настройки доступны для сборок 1.10.4 и 2.0.0.");
        _files = Enumerable.Range(0, version == "2.0.0" ? 5 : 4).Select(i => Read(At(i))).ToArray();
        var game = "disabled";
        var tcp = DefaultRange;
        var udp = DefaultRange;
        foreach (var line in Text(_files[0]).ToLowerInvariant().Split(['\r','\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('=', 2);
            if (parts.Length == 1 && line is "tcp" or "udp" or "all") game = line;
            else if (parts.Length == 2 && parts[0] == "mode") game = parts[1];
            else if (parts.Length == 2 && parts[0] == "tcp") tcp = parts[1];
            else if (parts.Length == 2 && parts[0] == "udp") udp = parts[1];
            else throw new InvalidDataException("Неизвестный формат game_filter.enabled. Файл оставлен без изменений.");
        }
        var list = _files[2] ?? throw new InvalidDataException("Не найден lists/ipset-all.txt.");
        var ip = list.Length == 0 ? "any" : Text(list) == Marker ? "none" : IsList(list) ? "loaded"
            : throw new InvalidDataException("Не удалось однозначно определить IPSet. Проверьте список.");
        var yt = "disabled";
        if (version == "2.0.0")
        {
            var setting = Text(_files[4]);
            yt = _files[4] == null ? "ws-disorder" : setting.StartsWith("mode=", StringComparison.OrdinalIgnoreCase)
                ? setting[5..].ToLowerInvariant() : throw new InvalidDataException("Неизвестный формат youtube_ws.enabled.");
        }
        Values = Validate(new FilterValues(game, tcp, udp, ip, _files[3] != null, yt));
    }

    internal bool Matches(ServiceOptions other) => Root == other.Root && Version == other.Version &&
        _files.Select((file, i) => Same(file, other._files[i])).All(same => same);

    internal string Fingerprint()
    {
        var key = $"{Values.Game}|{Values.Tcp}|{Values.Udp}|{Values.Ip}|{Values.Youtube}|";
        return key + Convert.ToHexString(SHA256.HashData(_files[2]!));
    }

    private static byte[] Bytes(string value) => Encoding.ASCII.GetBytes(value);
    private static bool Same(byte[]? a, byte[]? b) => a == null ? b == null : b != null && a.AsSpan().SequenceEqual(b);

    internal FilterValues Prepare(FilterValues draft) => Validate(draft with
    {
        Tcp = draft.Game is "tcp" or "all" ? draft.Tcp : Values.Tcp,
        Udp = draft.Game is "udp" or "all" ? draft.Udp : Values.Udp
    });

    internal ServiceOptions Save(FilterValues draft)
    {
        var next = Prepare(draft);
        var target = _files.ToArray();
        if (next.Game != Values.Game || next.Tcp != Values.Tcp || next.Udp != Values.Udp)
            target[0] = Bytes($"mode={next.Game}\r\ntcp={next.Tcp}\r\nudp={next.Udp}\r\n");
        if (next.Ip != Values.Ip)
        {
            if (Values.Ip == "loaded") target[1] = _files[2];
            target[2] = next.Ip switch
            {
                "none" => Bytes(Marker + "\r\n"),
                "any" => Array.Empty<byte>(),
                _ => IsList(_files[1]) ? _files[1] : throw new InvalidDataException("Нет сохранённого списка IPSet. Обновите его в service.bat.")
            };
        }
        if (next.Updates != Values.Updates) target[3] = next.Updates ? Bytes("ENABLED\r\n") : null;
        if (Version == "2.0.0" && next.Youtube != Values.Youtube) target[4] = Bytes($"mode={next.Youtube}\r\n");
        return Commit(target);
    }

    internal ServiceOptions Restore(ServiceOptions original)
    {
        if (Root != original.Root || Version != original.Version) throw new IOException("Сборка изменилась.");
        return Commit(original._files);
    }

    private static void Write(string path, byte[]? content)
    {
        CheckPath(path);
        if (content == null) { File.Delete(path); return; }
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(content);
            File.Move(tmp, path, true);
        }
        finally { try { File.Delete(tmp); } catch (IOException) { } }
    }

    private string BackupRoot =>
#if ZAPGUI_FILTER_CHECKS
        Path.Combine(Root, "test-backups");
#else
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapGui", "filter-backups");
#endif

    private ServiceOptions Commit(byte[]?[] target)
    {
        var changed = new List<int>();
        for (var i = 0; i < _files.Length; i++)
        {
            if (!Same(_files[i], Read(At(i)))) throw new IOException("Файлы изменены вне ZapGui. Нажмите «Перечитать».");
            if (!Same(_files[i], target[i])) changed.Add(i);
        }
        if (changed.Count == 0) return this;
        var backup = Path.Combine(BackupRoot, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        foreach (var i in changed)
            if (_files[i] is { } data) File.WriteAllBytes(Path.Combine(backup, Path.GetFileName(Paths[i])), data);
        File.WriteAllLines(Path.Combine(backup, "manifest.txt"), changed.Select(i => Paths[i] + (_files[i] == null ? " absent" : " saved")));
        var written = new Stack<int>();
        try
        {
            foreach (var i in changed)
            {
                if (!Same(Read(At(i)), _files[i])) throw new IOException("Обнаружено внешнее изменение.");
                Write(At(i), target[i]);
                written.Push(i);
            }
            var applied = new ServiceOptions(Root, Version);
            if (changed.Any(i => !Same(applied._files[i], target[i]))) throw new IOException("Проверка записи не пройдена.");
            return applied;
        }
        catch
        {
            var failed = false;
            foreach (var i in written)
            {
                try
                {
                    if (Same(Read(At(i)), target[i])) Write(At(i), _files[i]);
                    else failed = true;
                }
                catch (Exception) { failed = true; }
            }
            if (failed) throw new IOException("Откат не завершён. Копия — " + backup);
            throw;
        }
    }
}
