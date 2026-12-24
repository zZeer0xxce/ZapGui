using System;
using System.IO;
using Avalonia;
using Avalonia.Media;

namespace ZapGui.Desktop.Services;

internal static class AccentPalette
{
    internal static readonly string[] Names = ["Void","Ocean","Aurora","Crimson","Solar","Sakura","Frost","AMOLED","Galaxy"];
    internal static readonly string[] Hex = ["#C084FC","#79B4FF","#54DDDA","#FF7387","#FFC569","#FA8ED0","#275FAD","#DFDFE5","#AF95FF"];
    private static readonly string FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapGui", "accent.txt");
    private static bool _loaded;
    internal static int Current { get; private set; }

    internal static void Load()
    {
        if (_loaded || Application.Current == null) return;
        _loaded = true;
        int id = 0;
        try
        {
            if (File.Exists(FileName) && new FileInfo(FileName).Length <= 32)
            {
                var old = File.ReadAllText(FileName).Trim();
                id = old switch { "#75E6A3" => 2, "#FF907C" => 3, _ => Math.Max(0, Array.IndexOf(Hex,old)) };
            }
        }
        catch (Exception) { }
        Apply(id);
    }

    internal static bool Select(int id)
    {
        Apply(id);
        var tmp = FileName + "." + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(tmp, Hex[id]);
            File.Move(tmp, FileName, true);
            return true;
        }
        catch (Exception) { return false; }
        finally { try { File.Delete(tmp); } catch (Exception) { } }
    }

    internal static void Apply(int id)
    {
        Current = id;
        ThemeColors.Apply(id);
        var resources = Application.Current!.Resources;
        var accent = Color.Parse(Hex[id]);
        Color Tint(string value)
        {
            var c = Color.Parse("#" + value);
            if (id == 0) return c;
            if (id == ThemeColors.Frost)
            {
                if (value.Length == 8) return Color.FromArgb(c.A, 47, 105, 179);
                return Color.Parse(value switch
                {
                    "2C1844" or "2D203C" or "2D1F40" or "302043" => "#DFEDFF",
                    "362051" or "4D286B" => "#CEE3FD",
                    "41344F" or "49365E" or "59476A" or "584473" => "#B1C9E6",
                    "7E22CE" => "#C2DAF7",
                    "EACFFF" => "#123E74",
                    _ => "#21549A"
                });
            }
            double level = c.B / 252d;
            byte Mix(byte v) => (byte)Math.Clamp(Math.Round(v * level), 0, 255);
            if (c.R > 195 && c.G > 132)
            {
                double white = (c.G - 132) / 123d;
                byte Light(byte v) => (byte)Math.Round(v + (255 - v) * white);
                return Color.FromArgb(c.A, Light(accent.R), Light(accent.G), Light(accent.B));
            }
            return Color.FromArgb(c.A, Mix(accent.R), Mix(accent.G), Mix(accent.B));
        }
        foreach (var name in new[] { "Accent", "AccentLight", "AccentDark", "AccentMuted" })
        {
            if (id == 0 && !_customized) continue;
            var color = name switch
            {
                "AccentLight" => accent,
                "AccentDark" => Tint("7E22CE"),
                "AccentMuted" => Tint("29A855F7"),
                _ => Tint("A855F7")
            };
            resources[name + "Color"] = color;
            resources[name + "Brush"] = new SolidColorBrush(color);
        }
        _customized = id != 0;
        foreach (var value in new[] { "007B32C3", "007D34DF", "009943FF", "00A855F7", "09A855F7", "0EA855F7", "16A855F7", "16C084FC", "24B073FF", "29A855F7", "2C1844", "2D1F40", "2D203C", "302043", "349933E8", "362051", "39A855F7", "41344F", "44A855F7", "45C084FC", "49365E", "4D286B", "508D37E5", "50C084FC", "529B46F6", "54B476F5", "55B47CFA", "584473", "59476A", "59B477F5", "60A855F7", "64B778EF", "64C084FC", "65B478FA", "706D3DA6", "71598A", "7434B7", "94B660FF", "9745E4", "98C084FC", "A6B66BFF", "AAC084FC", "BDA6E0", "C084FC", "CE9BFF", "D1A1FF", "D4A5FF", "D6CD91FF", "D8B4FE", "DAA5FF", "DEB0FF", "DFBFFF", "EACFFF" })
        {
            var color = Tint(value);
            resources["VoidColor" + value] = color;
            resources["VoidBrush" + value] = new SolidColorBrush(color);
        }
        resources["VoidHalo"] = BoxShadows.Parse($"0 0 44 4 {Tint("804F1399")}, 0 0 16 1 {Tint("8AA855F7")}");
        resources["VoidMarker"] = BoxShadows.Parse($"0 0 12 3 {Tint("A0A855F7")}");
    }
    private static bool _customized;
}
