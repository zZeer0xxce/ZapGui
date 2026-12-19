using System;
using System.Collections.Generic;
using System.Globalization;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed record ActivityBar(string Label, string Tip, double Size);
public sealed partial record ActivityCell(string Tip, string Color);
public sealed record ActivityEntry(string Date, string Name, string Length, string State, string Tip);
public sealed partial record ActivitySlice(string Name, string Color, string Value, string Percent, double Begin, double Share);
public sealed class StatisticsViewModel : SectionViewModel
{
    private readonly HomeViewModel _home;
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly string[] Colors = ["#C084FC","#818CF8","#5DDAC5","#F2AB72","#F17CAD","#70708B"];
    private static readonly string[] Shades = ["#282630","#493264","#7442A0","#9D59DA","#D39DFF"];
    private int _period = 7;
    private int _page;
    private const int PageSize = 10;
    private string _search = "";
    private DateOnly _calendarDate;

    public string Search
    {
        get => _search;
        set
        {
            this.RaiseAndSetIfChanged(ref _search, value ?? "");
            _page = 0;
            HistoryPage();
        }
    }
    public bool NoSearch => string.IsNullOrEmpty(Search);
    public bool Week => _period == 7;
    public bool Month => _period == 30;
    public bool Year => _period == 12;
    public bool Offline => !_home.StorageReady;
    public bool Empty => _home.History.Count == 0;
    public string Today { get; private set; } = "";
    public string ThisWeek { get; private set; } = "";
    public string ThisMonth { get; private set; } = "";
    public string Total { get; private set; } = "";
    public string Launches { get; private set; } = "";
    public string Average { get; private set; } = "";
    public string Longest { get; private set; } = "";
    public string Streak { get; private set; } = "";
    public string Best { get; private set; } = "";
    public string Favorite { get; private set; } = "";
    public string RangeTitle { get; private set; } = "";
    public string Peak { get; private set; } = "";
    public string ActiveDays { get; private set; } = "";
    public string ShareCount { get; private set; } = "";
    public ActivityBar[] Bars { get; private set; } = [];
    public ObservableCollection<ActivityCell> Cells { get; private set; } = new();
    public ActivitySlice[] Slices { get; private set; } = [];
    public ActivityEntry[] Rows { get; private set; } = [];
    public string PageLabel { get; private set; } = "";
    public bool NoRows => Rows.Length == 0;
    public bool CanBack => _page > 0;
    public bool CanNext { get; private set; }
    public ICommand Period { get; }
    public ICommand Back { get; }
    public ICommand Next { get; }

    internal StatisticsViewModel(Action<SectionViewModel> navigate, HomeViewModel home) : base("Статистика", "История сессий", navigate)
    {
        _home = home;
        Period = ReactiveCommand.Create<string>(mode =>
        {
            _period = mode switch { "month" => 30, "year" => 12, _ => 7 };
            Refresh();
        });
        Back = ReactiveCommand.Create(() => { if (CanBack) { _page--; HistoryPage(); } });
        Next = ReactiveCommand.Create(() => { if (CanNext) { _page++; HistoryPage(); } });
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IsActive) && IsActive) Refresh(); };
        home.ActivityChanged += () => { if (IsActive) Refresh(); };
    }

    private void Notify(params string[] properties)
    {
        foreach (var name in properties) this.RaisePropertyChanged(name);
    }

    internal void Refresh()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = new Dictionary<DateOnly,long>();
        var rows = _home.History;
        foreach (var row in rows)
            foreach (var pair in row.Days)
                days[pair.Key] = days.GetValueOrDefault(pair.Key) + pair.Value;
        var week = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var month = new DateOnly(today.Year, today.Month, 1);
        var total = rows.Sum(x => x.Duration);
        Today = ActivityDays.Duration(days.GetValueOrDefault(today));
        ThisWeek = ActivityDays.Duration(days.Where(x => x.Key >= week && x.Key <= today).Sum(x => x.Value));
        ThisMonth = ActivityDays.Duration(days.Where(x => x.Key >= month && x.Key <= today).Sum(x => x.Value));
        Total = ActivityDays.Duration(total);
        Launches = rows.Count.ToString();
        Average = Empty ? "—" : ActivityDays.Duration(total / rows.Count);
        Longest = Empty ? "—" : ActivityDays.Duration(rows.Max(x => x.Duration));
        var streak = ActivityDays.Streak(days, today);
        Streak = streak.Current.ToString();
        Best = streak.Best.ToString();
        Chart(days, today, month);
        Calendar(days, week, today);
        Shares(rows, total);
        HistoryPage();
        Notify(nameof(Week),nameof(Month),nameof(Year),nameof(Offline),nameof(Empty),nameof(Today),nameof(ThisWeek),
            nameof(ThisMonth),nameof(Total),nameof(Launches),nameof(Average),nameof(Longest),nameof(Streak),
            nameof(Best),nameof(Favorite),nameof(RangeTitle),nameof(Peak),nameof(ActiveDays),
            nameof(ShareCount),nameof(Bars),nameof(Slices));
    }

    private void Chart(Dictionary<DateOnly,long> days, DateOnly today, DateOnly month)
    {
        var start = Year ? month.AddMonths(-11) : today.AddDays(1-_period);
        var buckets = new long[_period];
        foreach (var (date,ms) in days)
        {
            if (date < start || date > today) continue;
            var index = Year ? (date.Year-start.Year)*12+date.Month-start.Month : date.DayNumber-start.DayNumber;
            buckets[index] += ms;
        }
        var high = buckets.Max();
        RangeTitle = $"{start:dd.MM.yy} – {today:dd.MM.yy}   ·   {ActivityDays.Duration(buckets.Sum())}";
        Peak = "Максимум   " + ActivityDays.Duration(high);
        Bars = buckets.Select((ms,i) =>
        {
            var date = Year ? start.AddMonths(i) : start.AddDays(i);
            var label = Year ? date.ToString("MMM",Ru).TrimEnd('.') : Week ? date.ToString("ddd",Ru)
                : i % 5 == 0 || i == 29 ? date.ToString("dd") : "";
            var tip = date.ToString(Year ? "MMMM yyyy" : "dd MMMM yyyy", Ru) + "   ·   " + ActivityDays.Duration(ms);
            return new ActivityBar(label, tip, ms == 0 ? 0 : Math.Max(4, 116d * ms / high));
        }).ToArray();
    }

    private void Calendar(Dictionary<DateOnly,long> days, DateOnly week, DateOnly today)
    {
        var first = week.AddDays(-52*7);
        ActiveDays = $"Активных дней за 53 недели · {days.Count(x => x.Key >= first && x.Key <= today && x.Value > 0)}";
        ActivityCell Cell(int i)
        {
            var date = first.AddDays(i%53*7 + i/53);
            var ms = days.GetValueOrDefault(date);
            return date > today ? new ActivityCell("", "Transparent") :
                new ActivityCell($"{date:dd.MM.yyyy}   ·   {ActivityDays.Duration(ms)}", Shade(ms));
        }
        if (_calendarDate == today && Cells.Count == 371)
        {
            var index = (today.DayNumber-week.DayNumber)*53+52;
            var cell = Cell(index);
            if (Cells[index] != cell) Cells[index] = cell;
            return;
        }
        _calendarDate = today;
        Cells = new ObservableCollection<ActivityCell>(Enumerable.Range(0,371).Select(Cell));
        Notify(nameof(Cells));
    }

    private static string Shade(long ms) => Shades[ms switch
    {
        0 => 0, < 1800000 => 1, < 7200000 => 2, < 14400000 => 3, _ => 4
    }];

    private void Shares(List<SessionRow> rows, long total)
    {
        var groups = rows.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name:g.Key, Ms:g.Sum(x => x.Duration))).Where(x => x.Ms > 0)
            .OrderByDescending(x => x.Ms).ThenBy(x => x.Name).ToList();
        ShareCount = groups.Count.ToString();
        Favorite = groups.Count == 0 ? "—" : groups[0].Name;
        if (groups.Count > 6)
        {
            var rest = groups.Skip(5).Sum(x => x.Ms);
            groups.RemoveRange(5,groups.Count-5);
            groups.Add(("Остальные",rest));
        }
        double offset = 0;
        Slices = groups.Select((g,i) =>
        {
            var fraction = (double)g.Ms / total;
            var part = new ActivitySlice(g.Name,Colors[i],ActivityDays.Duration(g.Ms),
                fraction < 0.001 ? "< 0,1%" : (fraction*100).ToString("0.#",Ru)+"%",offset,fraction);
            offset += fraction;
            return part;
        }).ToArray();
    }

    private void HistoryPage()
    {
        var query = Search.Trim();
        var rows = _home.History.Where(r => r.Name.Contains(query,StringComparison.OrdinalIgnoreCase)).ToList();
        var pages = Math.Max(1,(rows.Count + PageSize - 1)/PageSize);
        _page = Math.Min(_page,pages-1);
        CanNext = _page + 1 < pages;
        PageLabel = $"{_page+1} / {pages}    ·    Найдено {rows.Count}";
        Rows = rows.Skip(_page*PageSize).Take(PageSize).Select(r =>
        {
            var start = DateTimeOffset.FromUnixTimeMilliseconds(r.Start).ToLocalTime();
            var end = DateTimeOffset.FromUnixTimeMilliseconds(r.End).ToLocalTime();
            var state = r.Id == _home.LiveId ? "Активна" : r.Done ? "Завершена" : "Прервана";
            var span = TimeSpan.FromMilliseconds(r.Duration);
            return new ActivityEntry($"{start:dd.MM.yy HH:mm}", r.Name,
                $"{(long)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}",state,
                $"{start:dd.MM.yyyy HH:mm:ss} – {end:dd.MM.yyyy HH:mm:ss}   ·   {r.Name}");
        }).ToArray();
        Notify(nameof(NoSearch),nameof(Rows),nameof(PageLabel),nameof(CanBack),nameof(CanNext),nameof(NoRows));
    }
}
