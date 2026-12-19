using System;
using System.Collections.Generic;
using System.Linq;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class HomeViewModel
{
    private SessionLedger? _ledger;
    internal SessionLedger? Ledger => _ledger;
    public AchievementsViewModel? Rewards { get; internal set; }
    private string? _sessionId;
    private string _sessionName = "";
    private long _startedUtc;
    private long _savedMs;
    public string StatisticsPeriod => _ledger == null ? "Без записи на диск" : "За всё время";

    internal List<SessionRow> History { get; private set; } = new();
    internal string? LiveId => _sessionId;
    internal bool StorageReady => _ledger != null;
    internal event Action? ActivityChanged;
    private readonly Dictionary<DateOnly,long> _days = new();
    private Dictionary<DateOnly,long> _activeDays = new();
    private long _sampleMs;
    private DateOnly _date = DateOnly.FromDateTime(DateTime.Now);
    private int _streak, _best;
    public string TodayTime => ActivityDays.Duration(_days.GetValueOrDefault(DateOnly.FromDateTime(DateTime.Now)));
    public string StreakText => _streak.ToString();
    public string BestText => $"Рекорд · {_best}";
    public System.Windows.Input.ICommand? OpenStatistics { get; internal set; }

    internal void UpdateDay()
    {
        _date = DateOnly.FromDateTime(DateTime.Now);
        (_streak, _best) = ActivityDays.Streak(_days, _date);
        this.RaisePropertyChanged(nameof(StreakText));
        this.RaisePropertyChanged(nameof(BestText));
        this.RaisePropertyChanged(nameof(TodayTime));
    }

    internal void CloseLedger()
    {
        if (_sessionId == null) return;
        _timer.Stop();
        _session.Stop();
        RecordTime(done: true);
    }

    private void LoadLedger()
    {
        try
        {
            _ledger = SessionLedger.Local();
            History = _ledger.ReadRows();
            foreach (var row in History)
                foreach (var pair in row.Days)
                    _days[pair.Key] = _days.GetValueOrDefault(pair.Key) + pair.Value;
            UpdateDay();
            var data = _ledger.Summary();
            _count = data.Count;
            _completed = data.Total;
            if (data.Last is TimeSpan last) LastSession = Format(last);
        }
        catch (Exception) { StorageFailed(); }
    }

    private void StorageFailed()
    {
        _ledger = null;
        this.RaisePropertyChanged(nameof(StatisticsPeriod));
        Toast.Show("Статистика недоступна", "Запись на диск отключена до перезапуска ZapGui.", warning: true);
    }

    private void BeginRecord(string config)
    {
        _sessionId = Guid.NewGuid().ToString("N");
        _startedUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _sessionName = config;
        _sampleMs = _savedMs = 0;
        _activeDays = new();
        History.Insert(0, new SessionRow(_sessionId, config, _startedUtc, _startedUtc, 0, false, _activeDays));
        RecordTime(force: true);
    }

    private void RecordTime(bool force = false, bool done = false)
    {
        if (_sessionId == null) return;
        var elapsed = _session.Elapsed.Ticks / TimeSpan.TicksPerMillisecond;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var today = DateOnly.FromDateTime(DateTime.Now);
        var first = !_days.ContainsKey(today);
        var delta = elapsed - _sampleMs;
        ActivityDays.Add(_activeDays, now, delta);
        ActivityDays.Add(_days, now, delta);
        if (_date != today || (first && delta > 0)) UpdateDay();
        else if (elapsed / 1000 != _sampleMs / 1000) this.RaisePropertyChanged(nameof(TodayTime));
        History[0] = History[0] with { End = now, Duration = elapsed, Done = done };
        var notify = elapsed / 5000 != _sampleMs / 5000;
        _sampleMs = elapsed;
        if (!force && !done && elapsed - _savedMs < 30000)
        {
            if (notify) ActivityChanged?.Invoke();
            return;
        }
        try
        {
            _ledger?.Save(_sessionId, _sessionName, _startedUtc,
                now, elapsed, done, _activeDays);
            _savedMs = elapsed;
        }
        catch (Exception) { StorageFailed(); }
        finally { if (done) _sessionId = null; }
        Rewards?.Sync();
        ActivityChanged?.Invoke();
    }
}
