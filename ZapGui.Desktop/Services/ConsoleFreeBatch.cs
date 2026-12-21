using System;
using System.IO;
using System.Text;

namespace ZapGui.Desktop.Services;

internal sealed class ConsoleFreeBatch : IDisposable
{
    private readonly string _path;
    private readonly FileStream _guard;
    internal string FileName => Path.GetFileName(_path);

    internal static string Transform(string text, string engine)
    {
        if (engine is not ("winws.exe" or "winws2.exe")) throw new InvalidDataException();
        var prefix = "start \"zapret: %~n0\" /min ";
        var command = prefix + "\"%BIN%" + engine + "\" ";
        int pos = text.IndexOf(command, StringComparison.OrdinalIgnoreCase);
        if (pos < 1 || text[pos - 1] != '\n' ||
            pos != text.LastIndexOf(command, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Неизвестный формат запуска конфигурации.");
        return text.Remove(pos, prefix.Length);
    }

    internal ConsoleFreeBatch(BuildCatalog build, string name)
    {
        BuildFiles.Verify(build, name);
        using var source = File.OpenRead(Path.Combine(build.Root, name + ".bat"));
        BuildFiles.Verify(build, name);
        using var reader = new StreamReader(source, new UTF8Encoding(false, true));
        var bytes = Encoding.UTF8.GetBytes(Transform(reader.ReadToEnd(), build.Engine));
        _path = Path.Combine(build.Root, "ZapGui-" + Guid.NewGuid().ToString("N") + ".cmd");
        using (var file = new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            file.Write(bytes);
        try
        {
            _guard = File.OpenRead(_path);
            try
            {
                if (_guard.Length != bytes.Length) throw new InvalidDataException();
                var check = new byte[bytes.Length];
                _guard.ReadExactly(check);
                if (!bytes.AsSpan().SequenceEqual(check)) throw new InvalidDataException();
            }
            catch { _guard.Dispose(); throw; }
        }
        catch { Remove(); throw; }
    }

    private void Remove()
    {
        try { File.Delete(_path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose() { _guard.Dispose(); Remove(); }
}
