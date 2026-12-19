using System;
using System.Collections.Generic;
using System.Linq;

namespace ZapGui.Desktop.Services;

internal sealed record SessionRow(string Id, string Name, long Start, long End, long Duration,
    bool Done, Dictionary<DateOnly,long> Days);

internal static class ActivityDays
{
    internal static void Add(Dictionary<DateOnly,long> days, long end, long duration, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var cursor = end - duration;
        while (cursor < end)
        {
            var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(cursor), zone);
            var day = DateOnly.FromDateTime(local.Date);
            var next = local.Date.AddDays(1);
            while (zone.IsInvalidTime(next)) next = next.AddMinutes(1);
            var midnight = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(next, zone)).ToUnixTimeMilliseconds();
            var until = Math.Min(end, Math.Max(cursor + 1, midnight));
            days[day] = days.GetValueOrDefault(day) + until - cursor;
            cursor = until;
        }
    }

    internal static (int Current,int Best) Streak(Dictionary<DateOnly,long> days, DateOnly today)
    {
        int run = 0, best = 0;
        DateOnly? last = null;
        foreach (var day in days.Keys.Where(d => d <= today && days[d] > 0).OrderBy(d => d))
        {
            run = last?.AddDays(1) == day ? run + 1 : 1;
            best = Math.Max(best, run);
            last = day;
        }
        return (last == today || last == today.AddDays(-1) ? run : 0, best);
    }

    internal static string Duration(long ms)
    {
        var t = TimeSpan.FromMilliseconds(ms);
        if (ms is > 0 and < 1000) return "< 1 с";
        if (t.TotalHours >= 1) return $"{(long)t.TotalHours} ч {t.Minutes:00} мин";
        return t.Minutes > 0 ? $"{t.Minutes} мин {t.Seconds:00} с" : $"{t.Seconds} с";
    }
}
