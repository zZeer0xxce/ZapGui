using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ZapGui.Desktop.Services;

internal sealed class SessionJob : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long PerProcessTime, PerJobTime;
        public uint Flags;
        public nuint Minimum, Maximum;
        public uint ActiveLimit;
        public nuint Affinity;
        public uint Priority, Scheduler;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public Limits Basic;
        public ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, IntPtr name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits limits, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsProcessInJob(SafeProcessHandle process, SafeFileHandle job, out bool inside);

    private readonly SafeFileHandle _job = CreateJobObjectW(IntPtr.Zero, IntPtr.Zero);

    private readonly OutputWriter _output;
    private Process? _shell;
    private ConsoleFreeBatch? _batch;

    internal SessionJob(OutputWriter output) => _output = output;

    public void Launch(BuildCatalog build, string name)
    {
        BuildFiles.Verify(build, name);
        var limits = new ExtendedLimits { Basic = new Limits { Flags = 0x2000 } };
        if (_job.IsInvalid || !SetInformationJobObject(_job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>()))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        _batch = new ConsoleFreeBatch(build, name);
        var shell = _shell = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            WorkingDirectory = build.Root,
            UseShellExecute = false,
            Arguments = "/d /q /v:off",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException();

        shell.OutputDataReceived += (_, e) => _output.Write(e.Data);
        shell.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data)) _output.Write("[stderr] " + e.Data);
        };
        shell.BeginOutputReadLine();
        shell.BeginErrorReadLine();
        using var input = shell.StandardInput;
        if (!AssignProcessToJobObject(_job, shell.SafeHandle))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        input.WriteLine($"call \".\\{_batch.FileName}\"");

    }

    public Process? FindEngine(BuildCatalog build)
    {
        var path = Path.GetFullPath(Path.Combine(build.Root, "bin", build.Engine));
        var list = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(build.Engine));
        Process? found = null;
        try
        {
            foreach (var process in list)
            {
                try
                {
                    if (IsProcessInJob(process.SafeHandle, _job, out var inside) && inside
                        && string.Equals(process.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase))
                    {
                        found = process;
                        break;
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
            return found;
        }
        finally
        {
            foreach (var process in list)
                if (process != found) process.Dispose();
        }
    }

    public void Dispose()
    {
        _job.Dispose();
        try { _shell?.WaitForExit(1200); }
        catch (InvalidOperationException) { }
        finally
        {
            _shell?.Dispose();
            _batch?.Dispose();
        }
    }
}
