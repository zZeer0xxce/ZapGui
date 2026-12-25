using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace ZapGui.Desktop.Services;

internal static class WinterEvent
{
    internal const string Id = "new_year_2027";
    internal static bool Eligible(DateTimeOffset now, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(now, zone) is { Year: 2027, Month: 1, Day: 1, Hour: < 12 };
}

internal sealed record Identity(string Name, string Avatar, string Badge, bool Visible,string Trim="",string Pin="");
internal sealed record Goal(string Id, string Name, string Hint, int Tier, long Value, long Target, bool Secret = false)
{
    internal int Points => Id == WinterEvent.Id ? 2027 : Tier switch { 0=>25, 1=>50, 2=>100, 3=>250, 4=>500, _=>1000 };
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
    private static readonly int[] RankStarts = [1, 10, 20, 35, 50, 70, 100];
    internal static int RankStart(int index) => RankStarts[index];
    internal static long RankThreshold(int index)
    {
        long xp = 0;
        for (int level = 1; level < RankStart(index); level++) xp += Cost(level);
        return xp;
    }
    internal int Rank
    {
        get
        {
            int level = Level;
            for (int i = RankStarts.Length - 1; i > 0; i--)
                if (level >= RankStarts[i]) return i;
            return 0;
        }
    }
    internal static Goal[] Evaluate(List<SessionRow> rows, bool tested, DateOnly today, bool holiday = false)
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
        const long minute = 60_000L;
        const long hour = 60 * minute;
        var active = days.Where(x => x.Key <= today && x.Value >= 30 * minute).Select(x => x.Key).ToHashSet();
        var weeks = active.GroupBy(d => d.DayNumber / 7);
        var workdays = weeks.Select(w => w.Count(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))).DefaultIfEmpty().Max();
        var weekends = active.Count(d => d.DayOfWeek == DayOfWeek.Sunday && active.Contains(d.AddDays(-1)));
        var perConfig = rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Sum(r => r.Duration)).ToArray();
        var mornings = new HashSet<DateOnly>();
        var evenings = new HashSet<DateOnly>();
        bool mirror = false, friday = false, afterDark = false;
        foreach (var row in rows)
        {
            if (row.Duration < 10 * minute) continue;
            var at = DateTimeOffset.FromUnixTimeMilliseconds(row.Start).LocalDateTime;
            var date = DateOnly.FromDateTime(at);
            if (date > today) continue;
            if (at.Hour is >= 5 and < 9) mornings.Add(date);
            if (at.Hour is >= 18 and < 23) evenings.Add(date);
            mirror |= at.Hour == at.Minute;
            friday |= at.Day == 13 && at.DayOfWeek == DayOfWeek.Friday;
            afterDark |= at.Hour is >= 1 and < 5 && row.Duration >= hour;
        }
        var monthly = active.GroupBy(d => (d.Year,d.Month)).Select(g=>g.Count()).DefaultIfEmpty().Max();
        var sameDayConfigs = new Dictionary<DateOnly,HashSet<string>>();
        foreach (var row in rows)
            foreach (var part in row.Days)
            {
                if (part.Value < 10 * minute || part.Key > today) continue;
                if (!sameDayConfigs.TryGetValue(part.Key, out var set))
                    sameDayConfigs[part.Key] = set = new(StringComparer.OrdinalIgnoreCase);
                set.Add(row.Name);
            }
        var variety = sameDayConfigs.Values.Select(x => x.Count).DefaultIfEmpty().Max();
        return [
            new("start","Первый импульс","Запустить первую сессию",0,rows.Count,1),
            Hours("Начало пути",1,0), Hours("На связи",10,1), Hours("Суточная норма",24,1),
            Hours("Сотня",100,2), Hours("Завсегдатай",500,3), Hours("Тысячник",1000,4), Hours("Вне времени",5000,5),
            new("configs","Исследователь","Запустить 5 разных конфигураций",1,configs,5),
            new("test","Испытатель","Завершить полное тестирование",2,tested ? 1 : 0,1),
            Chain("Привычка",7,2), Chain("Постоянство",30,3), Chain("Непрерывная серия",100,4),
            new("year","Старожил","Год с первой сессии",5,Math.Max(0,today.DayNumber-first.DayNumber),first.AddYears(1).DayNumber-first.DayNumber),
            new("midnight","На стыке дней","Провести одну сессию в двух календарных днях",2,rows.Any(r=>r.Days.Count>1)?1:0,1,true),
            new("marathon","Марафон","Накопить 8 часов в одной сессии",3,rows.Count==0?0:rows.Max(r=>r.Duration),28800000,true),
            new("ten_runs","Разминка","Провести 10 сессий по 30 минут или дольше",1,rows.Count(r=>r.Duration >= 30*minute),10),
            new("long_runs","Дальняя дистанция","Провести 5 сессий по 2 часа или дольше",2,rows.Count(r=>r.Duration >= 2*hour),5),
            new("anchor","Верный выбор","Накопить 50 ч на одной конфигурации",2,perConfig.DefaultIfEmpty().Max()/hour,50),
            new("trio","Трио","Накопить по часу на 3 разных конфигурациях",2,perConfig.Count(x=>x>=hour),3),
            new("morning","Жаворонок","В 3 разных дня начать сессию с 05:00 до 09:00 и провести в ней 10 минут",1,mornings.Count,3),
            new("evening","Вечерний эфир","В 5 разных дней начать сессию с 18:00 до 23:00 и провести в ней 10 минут",1,evenings.Count,5),
            new("weekday_set","Семь нот","Набрать по 30 минут в каждый день недели. Можно в разные недели",2,active.Select(d=>d.DayOfWeek).Distinct().Count(),7),
            new("workweek","Пятидневка","С понедельника по пятницу одной недели набрать по 30 минут в день",2,workdays,5),
            new("weekends","Выходные на связи","Три раза набрать по 30 минут в субботу и следующее воскресенье",2,weekends,3),
            new("month_grid","Плотный график","Набрать по 30 минут за 20 разных дней одного месяца",3,monthly,20),
            new("seasons","Времена года","Набрать по 30 минут за день в каждом из четырёх сезонов",4,active.Select(d=>d.Month%12/3).Distinct().Count(),4),
            new("clockwork","По расписанию","Набрать по 2 часа за 10 разных дней",2,days.Count(x=>x.Key<=today && x.Value>=2*hour),10),
            new("mirror","Зеркальное время","Начать сессию, когда часы и минуты совпадают, и провести в ней 10 минут",2,mirror?1:0,1,true),
            new("lucky13","Счастливое число","В пятницу, 13-го, начать сессию длительностью от 10 минут",3,friday?1:0,1,true),
            new("owl","Полуночник","Начать сессию с 01:00 до 05:00 и провести в ней час",2,afterDark?1:0,1,true),
            new(WinterEvent.Id,"Войти в Новый год","Открыть ZapGui 1 января 2027 года до полудня · Рамка «Морозное сияние» и титул «Вестник 2027»",5,holiday ? 1 : 0,1,true),
            new("tour","Турне","За один день провести по сессии от 10 минут на 3 разных конфигурациях",2,variety,3,true)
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
            CREATE TABLE IF NOT EXISTS profile_style(
              id INTEGER PRIMARY KEY CHECK(id=1), trim_id TEXT NOT NULL, pin_id TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS earned_rewards(
              code TEXT PRIMARY KEY NOT NULL, earned_utc INTEGER NOT NULL, points INTEGER NOT NULL CHECK(points>0));
            """;
        cmd.ExecuteNonQuery();
        cmd.CommandText = "SELECT nickname,avatar,badge,visible,COALESCE(trim_id,''),COALESCE(pin_id,'') FROM local_profile LEFT JOIN profile_style USING(id) WHERE id=1";
        using var r = cmd.ExecuteReader();
        r.Read();
        return new Identity(r.GetString(0),r.GetString(1),r.GetString(2),r.GetBoolean(3),r.GetString(4),r.GetString(5));
    }

    internal void SaveIdentity(Identity profile)
    {
        using var disk = _memory == null ? Open() : null;
        var db=_memory ?? disk!;
        using var transaction=db.BeginTransaction();
        using var cmd=db.CreateCommand();
        cmd.Transaction=transaction;
        cmd.CommandText = "UPDATE local_profile SET nickname=$name,avatar=$avatar,badge=$badge,visible=$show WHERE id=1";
        cmd.Parameters.AddWithValue("$name",profile.Name);
        cmd.Parameters.AddWithValue("$avatar",profile.Avatar);
        cmd.Parameters.AddWithValue("$badge",profile.Badge);
        cmd.Parameters.AddWithValue("$show",profile.Visible?1:0);
        cmd.ExecuteNonQuery();
        cmd.CommandText="INSERT OR REPLACE INTO profile_style(id,trim_id,pin_id) VALUES(1,$trim,$pin)";
        cmd.Parameters.Clear();
        cmd.Parameters.AddWithValue("$trim",profile.Trim);
        cmd.Parameters.AddWithValue("$pin",profile.Pin);
        cmd.ExecuteNonQuery();
        transaction.Commit();
    }

    internal AwardState Award(List<SessionRow> rows, bool tested, DateTimeOffset now, bool windowOpen = false)
    {
        var goals = AwardState.Evaluate(rows,tested,DateOnly.FromDateTime(now.LocalDateTime),
            windowOpen && WinterEvent.Eligible(now, TimeZoneInfo.Local));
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
