using System;
using System.Linq;
using System.Threading.Tasks;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class HomeViewModel
{
    public bool TestingNow { get; private set; }
    internal event Action? ScoresChanged;
    private ProbeScore[] _scores = [];
    internal ProbeScore? ScoreFor(string name) => Array.Find(_scores, s => s.Name == name);
    internal void PublishScores(ProbeScore[] scores)
    {
        _scores = scores;
        ScoresChanged?.Invoke();
    }

    internal bool BeginTests()
    {
        if (IsBusy || !CanToggle) return false;
        TestingNow = true;
        this.RaisePropertyChanged(nameof(TestingNow));
        Installation.SetLocked(true);
        Refresh();
        return true;
    }

    internal bool ManagedAlive => IsRunning && _host is { Ended: false };

    internal async Task PauseForTests()
    {
        if (!TestingNow || !ManagedAlive || _host == null)
            throw new InvalidOperationException("Исходная сессия завершилась.");
        _timer.Stop();
        _session.Stop();
        RecordTime(force: true);
        Change(Phase.Stopping);
        try { await _host.StopAsync(); }
        finally
        {
            _host.Dispose();
            _host = null;
            Change(Phase.Off);
        }
    }

    internal async Task EndTests(bool restore)
    {
        try
        {
            if (!restore) return;
            Change(Phase.Starting);
            _host = new SessionHost();
            await _host.StartAsync(Installation.Folder, Configuration);
            _session.Start();
            Change(Phase.Running);
            _timer.Start();
        }
        catch
        {
            _host?.Dispose();
            _host = null;
            RecordTime(done: true);
            LastSession = Format(_session.Elapsed);
            _completed += _session.Elapsed;
            _session.Reset();
            this.RaisePropertyChanged(nameof(LastSession));
            Change(Phase.Off, "Сессия не восстановлена. Проверьте процессы перед запуском.");
            throw;
        }
        finally
        {
            TestingNow = false;
            if (!IsRunning && TimerActive) SetStopTimer(0);
            this.RaisePropertyChanged(nameof(TestingNow));
            Installation.SetLocked(_phase != Phase.Off);
            Refresh();
        }
    }
}
