using System;
using System.IO;

namespace ZapGui.Desktop.Services;

internal static class TrayPreference
{
    private static string Location => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapGui", "close-to-tray.txt");

    internal static bool Load()
    {
        try { return !File.Exists(Location) || File.ReadAllText(Location).Trim() == "1"; }
        catch (Exception) { return false; }
    }

    internal static bool Save(bool value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
            File.WriteAllText(Location, value ? "1" : "0");
            return true;
        }
        catch (Exception) { return false; }
    }
}
