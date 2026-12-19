using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace ZapGui.Desktop.Services;

internal sealed record Identity(string Name, string Avatar, string Badge, bool Visible);
internal sealed record Goal(string Id, string Name, string Hint, int Tier, long Value, long Target, bool Secret = false)
{
    internal int Points => Tier switch { 0=>25, 1=>50, 2=>100, 3=>250, 4=>500, _=>1000 };
    internal double Ratio => Math.Clamp((double)Value / Target,0,1);
}

internal sealed record AwardState(Goal[] Goals, Dictionary<string,long> Won, long Regular, long Bonus, string[] Added)
{
    internal long Total => Regular + Bonus;
    internal static long Cost(int level) => 100L + (level-1)*10L;
    internal static int LevelFor(long total)
    {
        int n = 1;
        while (total >= Cost(n)) { total -= Cost(n); n++; }
        return n;
    }
    internal int Level => LevelFor(Total);
    internal long Progress => Total - (Level-1L)*(100+5L*(Level-2));
    internal int Rank => Level switch { <10=>0,<20=>1,<35=>2,<50=>3,<70=>4,<100=>5,_=>6 };
    internal static Goal[] Evaluate(List<SessionRow> rows, bool tested, DateOnly today)
    {
        var days = new Dictionary<DateOnly,long>();
        foreach (var row in rows)
            foreach (var pair in row.Days)
                days[pair.Key] = days.GetValueOrDefault(pair.Key) + pair.Value;
        var streak = ActivityDays.Streak(days,today).Best;
        var first = rows.Count == 0 ? today : DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(rows.Min(r=>r.Start)).LocalDateTime);
        var elapsed = rows.Sum(r=>r.Duration);
        var configs = rows.Select(r=>r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Goal Hours(string name,int h,int tier) => new("hours"+h,name,$"Накопить {h} ч работы",tier,elapsed,h*3600000L);
        Goal Chain(string name,int d,int tier) => new("days"+d,name,$"Быть активным {d} дней подряд",tier,streak,d);
        return [
            new("start","Первый импульс","Запустить первую сессию",0,rows.Count,1),
            Hours("Начало пути",1,0), Hours("На связи",10,1), Hours("Суточная норма",24,1),
            Hours("Сотня",100,2), Hours("Завсегдатай",500,3), Hours("Тысячник",1000,4), Hours("Вне времени",5000,5),
            new("configs","Исследователь","Запустить 5 разных конфигураций",1,configs,5),
            new("test","Испытатель","Завершить полное тестирование",2,tested ? 1 : 0,1),
            Chain("Привычка",7,2), Chain("Постоянство",30,3), Chain("Непрерывная серия",100,4),
            new("year","Старожил","Год с первой сессии",5,Math.Max(0,today.DayNumber-first.DayNumber),first.AddYears(1).DayNumber-first.DayNumber),
            new("midnight","На стыке дней","Провести одну сессию в двух календарных днях",2,rows.Any(r=>r.Days.Count>1)?1:0,1,true),
            new("marathon","Марафон","Накопить 8 часов в одной сессии",3,rows.Count==0?0:rows.Max(r=>r.Duration),28800000,true)
        ];
    }
}

internal sealed partial class SessionLedger
{
    internal Identity ReadIdentity()
    {
        using var disk = _memory == null ? Open() : null;
        using var cmd = (_memory ?? disk!).CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS local_profile(
              id INTEGER PRIMARY KEY CHECK(id=1), nickname TEXT NOT NULL, avatar TEXT NOT NULL,
              badge TEXT NOT NULL, visible INTEGER NOT NULL, regular_xp INTEGER NOT NULL DEFAULT 0);
            INSERT OR IGNORE INTO local_profile(id,nickname,avatar,badge,visible) VALUES(1,'Void','','',1);
            CREATE TABLE IF NOT EXISTS earned_rewards(
              code TEXT PRIMARY KEY NOT NULL, earned_utc INTEGER NOT NULL, points INTEGER NOT NULL CHECK(points>0));
            """;
        cmd.ExecuteNonQuery();
        cmd.CommandText = "SELECT nickname,avatar,badge,visible FROM local_profile WHERE id=1";
        using var r = cmd.ExecuteReader();
        r.Read();
        return new Identity(r.GetString(0),r.GetString(1),r.GetString(2),r.GetBoolean(3));
    }

    internal void SaveIdentity(Identity profile)
    {
        using var disk = _memory == null ? Open() : null;
        using var cmd = (_memory ?? disk!).CreateCommand();
        cmd.CommandText = "UPDATE local_profile SET nickname=$name,avatar=$avatar,badge=$badge,visible=$show WHERE id=1";
        cmd.Parameters.AddWithValue("$name",profile.Name);
        cmd.Parameters.AddWithValue("$avatar",profile.Avatar);
        cmd.Parameters.AddWithValue("$badge",profile.Badge);
        cmd.Parameters.AddWithValue("$show",profile.Visible?1:0);
        cmd.ExecuteNonQuery();
    }

    internal AwardState Award(List<SessionRow> rows, bool tested, DateTimeOffset now)
    {
        var goals = AwardState.Evaluate(rows,tested,DateOnly.FromDateTime(now.LocalDateTime));
        using var disk = _memory == null ? Open() : null;
        var db = _memory ?? disk!;
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE local_profile SET regular_xp=$xp WHERE id=1 AND regular_xp<$xp";
        cmd.Parameters.AddWithValue("$xp",rows.Sum(x=>x.Duration)/360000);
        cmd.ExecuteNonQuery();
        cmd.Parameters.Clear();
        cmd.CommandText = "SELECT regular_xp FROM local_profile WHERE id=1";
        var regular = Convert.ToInt64(cmd.ExecuteScalar());
        var added = new List<string>();
        cmd.CommandText = "INSERT OR IGNORE INTO earned_rewards(code,earned_utc,points) VALUES($id,$at,$points)";
        cmd.Parameters.AddWithValue("$at",now.ToUnixTimeMilliseconds());
        var code = cmd.Parameters.Add("$id",SqliteType.Text);
        var points = cmd.Parameters.Add("$points",SqliteType.Integer);
        foreach (var g in goals.Where(g=>g.Value>=g.Target))
        {
            code.Value = g.Id;
            points.Value = g.Points;
            if (cmd.ExecuteNonQuery()==1) added.Add(g.Id);
        }
        cmd.Parameters.Clear();
        cmd.CommandText = "SELECT code,earned_utc,points FROM earned_rewards";
        var won = new Dictionary<string,long>();
        long bonus = 0;
        using (var r = cmd.ExecuteReader())
            while (r.Read()) { won.Add(r.GetString(0),r.GetInt64(1)); bonus += r.GetInt64(2); }
        tx.Commit();
        return new AwardState(goals,won,regular,bonus,added.ToArray());
    }
}
