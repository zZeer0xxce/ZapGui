using System.Text.Json;

namespace ZapGui.Desktop.Services;

internal sealed record Look(int Tone = 0, int Frame = 0, int Power = 0, int Backdrop = 0,
    bool Animate = true, bool? Snow = null)
{
    public int PaletteVersion => 2;

    internal static Look? Decode(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var look = JsonSerializer.Deserialize<Look>(json);
        if (look == null || doc.RootElement.TryGetProperty(nameof(PaletteVersion), out _)) return look;
        return look with { Tone = look.Tone switch { 3 => 2, 5 => 3, 6 => 5, _ => look.Tone } };
    }
}

internal sealed partial class SessionLedger
{
    internal Look ReadLook(int oldTone)
    {
        using var disk = _memory == null ? Open() : null;
        using var cmd = (_memory ?? disk!).CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS appearance(id INTEGER PRIMARY KEY CHECK(id=1), settings TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "SELECT settings FROM appearance WHERE id=1";
        if (cmd.ExecuteScalar() is string json)
        {
            var look = Look.Decode(json);
            if (look is { Tone: >=0 and <9, Frame: >=0 and <4, Power: >=0 and <3, Backdrop: >=0 and <3 })
                return look;
        }
        return new Look(oldTone);
    }

    internal void SaveLook(Look look)
    {
        using var disk = _memory == null ? Open() : null;
        using var cmd = (_memory ?? disk!).CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO appearance(id,settings) VALUES(1,$json)";
        cmd.Parameters.AddWithValue("$json",JsonSerializer.Serialize(look));
        cmd.ExecuteNonQuery();
    }
}

