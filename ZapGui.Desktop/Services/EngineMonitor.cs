using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ZapGui.Desktop.Services;

internal sealed record EngineSnapshot(string Status, string Details, bool Free, bool Matched, string Clock)
{
    public static EngineSnapshot Pending { get; } = new("Проверка процессов…", "", false, false, "—");
    public static EngineSnapshot Failure(string reason) => new("Проверка недоступна", reason, false, false, "—");
}

internal static class EngineMonitor
{
    private const uint LimitedQuery = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags,
        StringBuilder path, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created,
        out long exited, out long kernel, out long user);

    public static EngineSnapshot Read(BuildCatalog catalog)
    {
        if (!OperatingSystem.IsWindows())
            return EngineSnapshot.Failure("Мониторинг поддерживается в Windows.");

        var expected = Path.GetFullPath(Path.Combine(catalog.Root, "bin", catalog.Engine));
        var lines = new List<string>();
        var match = false;
        var unknown = false;
        var clock = "—";

        foreach (var name in new[] { "winws", "winws2" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                foreach (var process in processes)
                {
                    var pid = process.Id;
                    var label = $"{name}.exe · PID {pid}";
                    using var handle = OpenProcess(LimitedQuery, false, pid);
                    var length = 32768;
                    var path = new StringBuilder(length);
                    if (handle.IsInvalid || !QueryFullProcessImageNameW(handle, 0, path, ref length))
                    {
                        var error = Marshal.GetLastWin32Error();
                        unknown = true;
                        lines.Add($"{label} · Путь недоступен ({error})");
                        continue;
                    }

                    var actual = path.ToString();
                    var same = string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
                    lines.Add($"{label} · {(same ? "Выбранная сборка" : "Другой путь")}\n{actual}");
                    if (!same) continue;
                    match = true;
                    if (GetProcessTimes(handle, out var start, out _, out _, out _))
                    {
                        var elapsed = DateTime.UtcNow - DateTime.FromFileTimeUtc(start);
                        if (elapsed >= TimeSpan.Zero)
                            clock = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
                    }
                }
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }

        if (lines.Count == 0)
            return new("Ядро не запущено", "Процессы winws.exe и winws2.exe не обнаружены.", true, false, "—");

        var status = lines.Count > 1 ? $"Найдено процессов: {lines.Count}"
            : unknown ? "Путь ядра не подтверждён"
            : match ? "Ядро запущено вне ZapGui" : "Ядро запущено из другой папки";
        return new(status, string.Join("\n\n", lines), false, match && lines.Count == 1, lines.Count == 1 ? clock : "—");
    }
}
