using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace ZapGui.Desktop.Services;

internal static class SessionOutput
{
    private static readonly Queue<string> Lines = new();
    private static int _revision;
    internal static int Revision { get { lock (Lines) return _revision; } }
    internal static string[] Snapshot() { lock (Lines) return Lines.ToArray(); }
    internal static void Clear() { lock (Lines) { Lines.Clear(); _revision++; } }
    internal static void Add(string text)
    {
        lock (Lines)
        {
            if (Lines.Count >= 600) Lines.Dequeue();
            Lines.Enqueue($"{DateTime.Now:HH:mm:ss}  {text}");
            _revision++;
        }
    }

    internal static async Task Receive(string key, CancellationToken token)
    {
        try
        {
            await using var server = new NamedPipeServerStream("ZapGui.Log." + key,
                PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync(token);
            using var reader = new StreamReader(server, Encoding.UTF8);
            while (await reader.ReadLineAsync(token) is string line)
                if (line.Length > 0) Add(line);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!token.IsCancellationRequested) Add("Канал вывода недоступен."); }
    }
}

internal sealed class OutputWriter : IDisposable
{
    private readonly Channel<string> _lines = Channel.CreateBounded<string>(
        new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly Task _pump;
    internal OutputWriter(string key) => _pump = Task.Run(() => Pump(key));
    internal void Write(string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            _lines.Writer.TryWrite(text.Length <= 2048 ? text : text[..2048] + "…");
    }

    private async Task Pump(string key)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", "ZapGui.Log." + key,
                PipeDirection.Out, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            await pipe.ConnectAsync(2000);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            await foreach (var line in _lines.Reader.ReadAllAsync()) await writer.WriteLineAsync(line);
        }
        catch (Exception) { }
    }

    public void Dispose()
    {
        _lines.Writer.TryComplete();
        _pump.Wait(250);
    }
}
