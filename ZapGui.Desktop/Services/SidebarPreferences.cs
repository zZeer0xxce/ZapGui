using System;
using System.Diagnostics;
using System.IO;
using System.Security;

namespace ZapGui.Desktop.Services;

internal static class SidebarPreferences
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZapGui", "sidebar.txt");

    public static bool ReadCollapsed()
    {
        try
        {
            return File.Exists(FilePath)
                && bool.TryParse(File.ReadAllText(FilePath), out var value)
                && value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning(ex.Message);
            return false;
        }
    }

    public static bool SaveCollapsed(bool collapsed)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, collapsed.ToString());
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Trace.TraceWarning(ex.Message);
            return false;
        }
    }
}
