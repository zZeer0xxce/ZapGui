using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ZapGui.Desktop.Services;

internal static class FlowsealReport
{
    internal static string Latest(string root, string name)
    {
        try
        {
            var folder = new DirectoryInfo(Path.Combine(root, "utils", "test results"));
            if (!folder.Exists) return "Отчётов пока нет. В service.bat выберите Run Tests и стандартную проверку.";
            var file = folder.EnumerateFiles("test_results_*.txt").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (file == null || file.Length > 4_000_000) return "Нет подходящего TXT-отчёта до 4 МБ.";
            return $"Flowseal · {name}   ·   {file.LastWriteTime:dd.MM.yyyy HH:mm}\n" +
                Parse(File.ReadLines(file.FullName), name);
        }
        catch (Exception) { return "Не удалось прочитать отчёт Flowseal."; }
    }

    internal static string Parse(IEnumerable<string> lines, string name)
    {
        var active = false;
        var targets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith("Config:", StringComparison.OrdinalIgnoreCase))
            {
                active = line.Equals($"Config: {name}.bat (Type: standard)", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!active || line.Length > 2048) continue;
            var match = Regex.Match(line, @"^(YouTube\w*|Discord\w*)\s*:\s*(.+?)\s*\|", RegexOptions.IgnoreCase);
            if (!match.Success) continue;
            var tests = Regex.Matches(match.Groups[2].Value, @"(?:HTTP|TLS1\.[23]):(\S+)", RegexOptions.IgnoreCase);
            if (tests.Count != 3) continue;
            targets[match.Groups[1].Value] = tests.Cast<Match>().Count(t => t.Groups[1].Value.Equals("OK", StringComparison.OrdinalIgnoreCase));
        }
        string Summary(string group)
        {
            var values = targets.Where(t => t.Key.StartsWith(group, StringComparison.OrdinalIgnoreCase)).ToArray();
            return group + (values.Length == 0 ? "   нет данных" : $"   {values.Sum(t => t.Value)}/{values.Length * 3} успешных проверок");
        }
        return targets.Count == 0 ? "Нет стандартных данных для выбранной конфигурации в последнем отчёте."
            : Summary("YouTube") + "\n" + Summary("Discord") + "\nHTTP, TLS 1.2 и TLS 1.3. Сеть отчёта неизвестна.";
    }
}
