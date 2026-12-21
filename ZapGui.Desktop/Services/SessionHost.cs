using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ZapGui.Desktop.Services;

internal sealed class SessionHost : IDisposable
{
    private readonly string _key = Guid.NewGuid().ToString("N");
    private readonly EventWaitHandle _ready;
    private readonly EventWaitHandle _stop;
    private Process? _host;
    private readonly CancellationTokenSource _output = new();
    private static string Prefix(string key) => @"Local\ZapGui_" + key;

    public SessionHost()
    {
        _ready = new EventWaitHandle(false, EventResetMode.ManualReset, Prefix(_key) + "_ready");
        _stop = new EventWaitHandle(false, EventResetMode.ManualReset, Prefix(_key) + "_stop");
    }

    public bool Ended => _host == null || _host.HasExited;

    public async Task StartAsync(string root, string config)
    {
        await Task.Run(() =>
        {
            var catalog = BuildCatalog.Inspect(root);
            BuildFiles.Verify(catalog, config);
            if (!EngineMonitor.Read(catalog).Free)
                throw new InvalidOperationException("Сначала проверьте запущенные процессы в настройках.");
            var exe = Environment.ProcessPath;
            if (!string.Equals(Path.GetFileName(exe), "ZapGui.Desktop.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Запустите ZapGui.Desktop.exe через Rider или из папки сборки.");
            var info = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };
            info.ArgumentList.Add("--zapgui-session");
            info.ArgumentList.Add(_key);
            info.ArgumentList.Add(Environment.ProcessId.ToString());
            info.ArgumentList.Add(root);
            info.ArgumentList.Add(config);
            SessionOutput.Add("Запрос запуска · " + config);
            _ = SessionOutput.Receive(_key, _output.Token);
            _host = Process.Start(info) ?? throw new InvalidOperationException("Помощник не запустился.");
        });

        while (!_ready.WaitOne(0))
        {
            if (_host!.HasExited)
                throw new InvalidOperationException(_host.ExitCode switch
                {
                    2 => "Запуск отменён.",
                    3 => "Обнаружено работающее ядро или другая сессия.",
                    4 => "Файлы изменились. Проверьте папку сборки.",
                    5 => "Ядро не запустилось за 30 с. Проверьте сборку и диагностические сообщения Windows.",
                    6 => "Не удалось создать группу процессов Windows или запустить сценарий.",
                    7 => "Не удалось связаться с помощником. Проверьте, что UAC использует ту же учётную запись.",
                    10 => "Для фонового запуска нужна запись в папку сборки Zapret.",
                    9 => "Не удалось открыть окно подтверждения. Запуск отменён.",
                    _ => $"Помощник завершился с кодом {_host.ExitCode}."
                });
            await Task.Delay(120);
        }
        if (Ended) throw new InvalidOperationException("Ядро завершилось во время запуска.");
    }

    public async Task StopAsync()
    {
        _stop.Set();
        if (_host != null && !await Task.Run(() => _host.WaitForExit(6000)))
            throw new TimeoutException("Остановка ещё не подтверждена. Проверьте процессы в настройках.");
    }

    public void Dispose()
    {
        _stop.Set();
        _output.Cancel();
        _output.Dispose();
        _host?.Dispose();
        _ready.Dispose();
        _stop.Dispose();
    }

    public static int Run(string[] args)
    {
        if (args.Length != 5 || !Guid.TryParseExact(args[1], "N", out _)
            || !int.TryParse(args[2], out var pid)) return 7;
        var error = 7;
        try
        {
            using var parent = Process.GetProcessById(pid);
            if (parent.HasExited || !string.Equals(parent.MainModule?.FileName,
                    Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return 7;
            using var ready = EventWaitHandle.OpenExisting(Prefix(args[1]) + "_ready");
            using var stop = EventWaitHandle.OpenExisting(Prefix(args[1]) + "_stop");
            using var gate = new Mutex(false, @"Local\ZapGui_SessionHost_v1");
            try
            {
                if (!gate.WaitOne(0)) return 3;
            }
            catch (AbandonedMutexException) { }

            try
            {
                error = 4;
                var build = BuildCatalog.Inspect(args[3]);
                var config = args[4];
                BuildFiles.Verify(build, config);
                error = 9;
                if (!ConfirmationApp.Ask(build.Root, config, parent, stop)) return 2;
                error = 7;
                if (parent.HasExited || stop.WaitOne(0)) return 2;
                if (!EngineMonitor.Read(build).Free) return 3;
                error = 6;
                using var output = new OutputWriter(args[1]);
                using var job = new SessionJob(output);
                job.Launch(build, config);
                var timeout = Stopwatch.StartNew();
                while (timeout.Elapsed < TimeSpan.FromSeconds(30))
                {
                    if (parent.HasExited || stop.WaitOne(120)) return 0;
                    using var engine = job.FindEngine(build);
                    if (engine == null) continue;
                    if (engine.WaitForExit(500)) return 5;
                    output.Write($"Запущен {build.Engine} · PID {engine.Id} · {config}");
                    ready.Set();
                    while (!parent.HasExited && !stop.WaitOne(180))
                        if (engine.HasExited) { output.Write($"Ядро завершилось · код {engine.ExitCode}"); return 8; }
                    output.Write("Остановка сессии · " + config);
                    return 0;
                }
                return 5;
            }
            finally
            {
                gate.ReleaseMutex();
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException) { return 4; }
        catch (UnauthorizedAccessException) when (error == 6) { return 10; }
        catch (Exception) { return error; }
    }
}
