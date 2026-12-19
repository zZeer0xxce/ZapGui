using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;

namespace ZapGui.Desktop.Services;

internal sealed partial class SessionLedger
{
    private readonly string _connection;
    internal static SessionLedger Local()
    {
#if ZAPGUI_FILTER_CHECKS
        return new SessionLedger(":memory:");
#else
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root)) throw new IOException();
        var folder = Directory.CreateDirectory(Path.Combine(root, "ZapGui"));
        return new SessionLedger(Path.Combine(folder.FullName, "zapgui.db"));
#endif
    }

    private readonly SqliteConnection? _memory;
    internal SessionLedger(string path)
    {
        _connection = new SqliteConnectionStringBuilder
        {
            DataSource = path, DefaultTimeout = 1, Pooling = false
        }.ToString();
        if (path == ":memory:") _memory = Open();
        using var disk = _memory == null ? Open() : null;
        using var cmd = (_memory ?? disk!).CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS sessions (
                id TEXT PRIMARY KEY NOT NULL,
                configuration TEXT NOT NULL,
                started_utc_ms INTEGER NOT NULL,
                checkpoint_utc_ms INTEGER NOT NULL,
                elapsed_ms INTEGER NOT NULL CHECK(elapsed_ms >= 0),
                finished INTEGER NOT NULL CHECK(finished IN (0,1))
            );
            CREATE TABLE IF NOT EXISTS session_days (
                session_id TEXT NOT NULL, day_number INTEGER NOT NULL, active_ms INTEGER NOT NULL CHECK(active_ms>=0),
                PRIMARY KEY(session_id,day_number)
            );
            CREATE INDEX IF NOT EXISTS sessions_time ON sessions(checkpoint_utc_ms);
            """;
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connection);
        try { db.Open(); return db; }
        catch { db.Dispose(); throw; }
    }

    internal (int Count, TimeSpan Total, TimeSpan? Last) Summary()
    {
        using var disk = _memory == null ? Open() : null;
        using var cmd = (_memory ?? disk!).CreateCommand();
        cmd.CommandText = """
            SELECT count(*), coalesce(sum(elapsed_ms),0),
                (SELECT elapsed_ms FROM sessions WHERE finished=1
                 ORDER BY checkpoint_utc_ms DESC, rowid DESC LIMIT 1)
            FROM sessions;
            """;
        using var r = cmd.ExecuteReader();
        r.Read();
        return (r.GetInt32(0), TimeSpan.FromMilliseconds(r.GetInt64(1)),
            r.IsDBNull(2) ? null : TimeSpan.FromMilliseconds(r.GetInt64(2)));
    }

    internal List<SessionRow> ReadRows()
    {
        using var disk = _memory == null ? Open() : null;
        using var cmd = (_memory ?? disk!).CreateCommand();
        cmd.CommandText = """
            SELECT s.id,s.configuration,s.started_utc_ms,s.checkpoint_utc_ms,s.elapsed_ms,s.finished,d.day_number,d.active_ms
            FROM sessions s LEFT JOIN session_days d ON d.session_id=s.id
            ORDER BY s.started_utc_ms DESC,s.id;
            """;
        using var reader = cmd.ExecuteReader();
        var rows = new List<SessionRow>();
        while (reader.Read())
        {
            var id = reader.GetString(0);
            if (rows.Count == 0 || rows[^1].Id != id)
                rows.Add(new SessionRow(id, reader.GetString(1), reader.GetInt64(2), reader.GetInt64(3),
                    reader.GetInt64(4), reader.GetBoolean(5), new()));
            if (!reader.IsDBNull(6))
                rows[^1].Days[DateOnly.FromDayNumber(reader.GetInt32(6))] = reader.GetInt64(7);
        }
        foreach (var row in rows)
            if (row.Days.Count == 0) ActivityDays.Add(row.Days, row.End, row.Duration);
        return rows;
    }

    internal void Save(string id, string name, long start, long checkpoint, long elapsed, bool done, Dictionary<DateOnly,long>? days = null)
    {
        using var disk = _memory == null ? Open() : null;
        var db = _memory ?? disk!;
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO sessions(id,configuration,started_utc_ms,checkpoint_utc_ms,elapsed_ms,finished)
            VALUES($id,$name,$start,$checkpoint,$elapsed,$done)
            ON CONFLICT(id) DO UPDATE SET checkpoint_utc_ms=excluded.checkpoint_utc_ms,
                elapsed_ms=excluded.elapsed_ms, finished=excluded.finished
            WHERE sessions.finished=0 AND excluded.elapsed_ms>=sessions.elapsed_ms;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$start", start);
        cmd.Parameters.AddWithValue("$checkpoint", checkpoint);
        cmd.Parameters.AddWithValue("$elapsed", elapsed);
        cmd.Parameters.AddWithValue("$done", done ? 1 : 0);
        if (cmd.ExecuteNonQuery() == 1 && days != null)
        {
            if (days.Values.Sum() != elapsed) throw new InvalidDataException("Сумма по дням не совпадает с временем сессии.");
            cmd.Parameters.Clear();
            cmd.CommandText = "DELETE FROM session_days WHERE session_id=$id";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO session_days VALUES($id,$day,$ms)";
            var day = cmd.Parameters.Add("$day", SqliteType.Integer);
            var ms = cmd.Parameters.Add("$ms", SqliteType.Integer);
            foreach (var pair in days)
            {
                day.Value = pair.Key.DayNumber;
                ms.Value = pair.Value;
                cmd.ExecuteNonQuery();
            }
        }
        tx.Commit();
    }
}

internal sealed class ActiveClock
{
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool QueryUnbiasedInterruptTime(out ulong ticks);
    private static long Now()
    {
        if (OperatingSystem.IsWindows() && QueryUnbiasedInterruptTime(out var ticks)) return (long)ticks;
        return Stopwatch.GetElapsedTime(0).Ticks;
    }
    private long _ticks;
    private long? _since;
    internal TimeSpan Elapsed => TimeSpan.FromTicks(_ticks + (_since is long t ? Math.Max(0L, Now() - t) : 0L));
    internal void Start() => _since ??= Now();
    internal void Restart() { Reset(); Start(); }
    internal void Stop() { _ticks = Elapsed.Ticks; _since = null; }
    internal void Reset() { _since = null; _ticks = 0; }
}
