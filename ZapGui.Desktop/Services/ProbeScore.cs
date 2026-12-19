using System;
using System.Collections.Generic;
using System.Linq;

namespace ZapGui.Desktop.Services;

public sealed record ProbeScore(string Name, int[] Samples, DateTimeOffset At)
{
    public const int Total = 6;
    [System.Text.Json.Serialization.JsonIgnore]
    public SiteReading YouTube => SiteReading.From(Samples, 0);
    [System.Text.Json.Serialization.JsonIgnore]
    public SiteReading Discord => SiteReading.From(Samples, 1);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool BothReady => Complete && YouTube.Good && Discord.Good;
    [System.Text.Json.Serialization.JsonIgnore]
    public int PrimaryHits => YouTube.Hits + Discord.Hits;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Complete => Samples.Length == Total;
    [System.Text.Json.Serialization.JsonIgnore]
    public int Hits => Samples.Count(n => n >= 0);
    [System.Text.Json.Serialization.JsonIgnore]
    public int Stable => Complete ? Enumerable.Range(0, 3).Count(i => Samples[i] >= 0 && Samples[i + 3] >= 0) : 0;
    [System.Text.Json.Serialization.JsonIgnore]
    public double Median
    {
        get
        {
            var times = Samples.Where(n => n >= 0).Order().ToArray();
            return times.Length == 0 ? double.PositiveInfinity :
                (times[(times.Length - 1) / 2] + (double)times[times.Length / 2]) / 2;
        }
    }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Rate => Complete ? $"{100.0 * Hits / Total:0}%" : $"{Samples.Length}/{Total} · неполный";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Delay => Hits == 0 ? "—" : $"{Median:0} мс";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Repeat => Complete ? $"{Stable}/3" : "—";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Date => At.ToLocalTime().ToString("dd.MM.yy HH:mm");
    public static ProbeScore[] Rank(IEnumerable<ProbeScore> scores) => scores
        .OrderByDescending(s => s.Complete).ThenByDescending(s => s.PrimaryHits).ThenByDescending(s => s.Hits)
        .ThenByDescending(s => s.Stable).ThenBy(s => s.Median).ToArray();

    public static ProbeScore? Best(IEnumerable<ProbeScore> scores) =>
        Rank(scores).FirstOrDefault(s => s.BothReady);
}

public sealed record SiteReading(int? First, int? Second, bool Busy = false)
{
    public static SiteReading From(int[] samples, int column, bool busy = false) =>
        new(samples.Length > column ? samples[column] : null,
            samples.Length > column + 3 ? samples[column + 3] : null, busy);

    public int Hits => (First is >= 0 ? 1 : 0) + (Second is >= 0 ? 1 : 0);
    public bool Good => Second.HasValue && Hits == 2;
    public bool Partial => Second.HasValue && Hits == 1;
    public bool Failed => Second.HasValue && Hits == 0;
    public string Status => Busy ? "Проверяем…" : Good ? "Доступен" : Partial ? "Нестабильно"
        : Failed ? "Не подтверждено" : First.HasValue ? "Один замер" : "Нет замеров";
    public string Short => !Second.HasValue ? "—" : $"{Hits}/2";
    public string RoundOne => Format(First);
    public string RoundTwo => Format(Second);
    public string Times => RoundOne + "   ·   " + RoundTwo;
    private static string Format(int? sample) => sample switch
    {
        null => "—",
        -2 => "Тайм-аут",
        -3 => "Ошибка DNS",
        -4 => "Ошибка TLS",
        -5 => "Нет соединения",
        -6 => "Ошибка прокси",
        -7 => "Ответ прерван",
        <= -100 => $"HTTP {-sample.Value}",
        < 0 => "Сбой",
        _ => $"{sample} мс"
    };
}
