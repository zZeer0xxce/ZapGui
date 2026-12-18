using System;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Threading;
using ReactiveUI;

namespace ZapGui.Desktop.ViewModels;

public sealed class HomeViewModel : SectionViewModel
{
    private enum Phase { Off, Starting, Running, Stopping }

    private readonly Stopwatch _session = new();
    private readonly DispatcherTimer _timer = new();
    private Phase _phase;
    private bool _restart;
    private TimeSpan _completed;
    private int _sessionCount = 126;
    private string _configuration = "GENERAL ALT2";

    public string[] Configurations { get; } = new[]
        { "GENERAL", "GENERAL ALT", "GENERAL ALT2", "GENERAL ALT3", "GENERAL ALT4" };

    public string Configuration
    {
        get => _configuration;
        set
        {
            if (CanSelect && Array.IndexOf(Configurations, value) >= 0)
                this.RaiseAndSetIfChanged(ref _configuration, value);
        }
    }

    public ICommand TogglePower { get; }
    public ICommand Restart { get; }
    public ICommand ShowAchievements { get; }
    public bool IsRunning => _phase == Phase.Running;
    public bool IsBusy => _phase is Phase.Starting or Phase.Stopping;
    public bool CanToggle => !IsBusy;
    public bool CanSelect => _phase == Phase.Off;
    public string ActionName => IsRunning ? "Остановить демосессию" : "Запустить демосессию";
    public string SelectionHint => CanSelect ? "Выбрать конфигурацию" : "Для смены конфигурации останови сессию";
    public string Status => _phase switch
    {
        Phase.Starting => "Запуск…",
        Phase.Running => "Сессия активна",
        Phase.Stopping when _restart => "Перезапуск…",
        Phase.Stopping => "Остановка…",
        _ => "Выключено"
    };

    private TimeSpan Elapsed => _completed + _session.Elapsed;
    public string Today => FormatDuration(TimeSpan.FromMinutes(272) + Elapsed);
    public string Total => FormatDuration(TimeSpan.FromMinutes(20538) + Elapsed);
    public string Sessions => $"Сессий · {_sessionCount}";
    public string Clock
    {
        get
        {
            var t = _session.Elapsed;
            return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
        }
    }

    internal HomeViewModel(Action<SectionViewModel> navigate, ICommand showAchievements)
        : base("Главная", "Управление демонстрационной сессией", navigate)
    {
        ShowAchievements = showAchievements;
        TogglePower = ReactiveCommand.Create(Toggle);
        Restart = ReactiveCommand.Create(RestartSession);
        _timer.Tick += OnTick;
    }

    private static string FormatDuration(TimeSpan t) => $"{(int)t.TotalHours} ч {t.Minutes:00} мин";

    private void Toggle()
    {
        if (CanSelect)
            Change(Phase.Starting);
        else if (IsRunning)
            Stop(false);
    }

    private void RestartSession()
    {
        if (IsRunning)
            Stop(true);
    }

    private void Stop(bool restart)
    {
        _restart = restart;
        _session.Stop();
        _completed += _session.Elapsed;
        _session.Reset();
        Change(Phase.Stopping);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        switch (_phase)
        {
            case Phase.Starting:
                _session.Restart();
                _sessionCount++;
                Change(Phase.Running);
                break;
            case Phase.Stopping:
                Change(_restart ? Phase.Starting : Phase.Off);
                break;
            case Phase.Running:
                RefreshTimes();
                break;
        }
    }

    private void Change(Phase phase)
    {
        _timer.Stop();
        _phase = phase;
        if (phase != Phase.Off)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(IsBusy ? 600 : 1000);
            _timer.Start();
        }

        this.RaisePropertyChanged(nameof(IsRunning));
        this.RaisePropertyChanged(nameof(IsBusy));
        this.RaisePropertyChanged(nameof(CanToggle));
        this.RaisePropertyChanged(nameof(CanSelect));
        this.RaisePropertyChanged(nameof(Status));
        this.RaisePropertyChanged(nameof(ActionName));
        this.RaisePropertyChanged(nameof(SelectionHint));
        this.RaisePropertyChanged(nameof(Sessions));
        RefreshTimes();
    }

    private void RefreshTimes()
    {
        this.RaisePropertyChanged(nameof(Clock));
        this.RaisePropertyChanged(nameof(Today));
        this.RaisePropertyChanged(nameof(Total));
    }
}
