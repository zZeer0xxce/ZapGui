using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class HomeViewModel : SectionViewModel
{
    private enum Phase { Off, Starting, Running, Stopping }

    private readonly ActiveClock _session = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private Phase _phase;
    private SessionHost? _host;
    private TimeSpan _completed;
    private int _count;
    private string _configuration = "";
    private string _notice = "";

    internal Action<string> Log { get; set; } = _ => { };
    public ToastViewModel Toast { get; } = new();
    public InstallationViewModel Installation { get; }
    internal ConfigurationProfiles Profiles { get; } = new();
    internal event Action? HistoryChanged;
    public sealed record Option(string FileName, string Label)
    {
        public override string ToString() => Label;
    }
    public Option[] Options { get; private set; } = [];
    public Option? SelectedOption
    {
        get => Array.Find(Options, item => item.FileName == Configuration);
        set
        {
            if (value != null && Array.Exists(Options, item => ReferenceEquals(item, value)))
                Configuration = value.FileName;
        }
    }

    internal void UpdateOptions()
    {
        Options = Array.ConvertAll(Configurations, name => new Option(name, Profiles.Label(name)));
        this.RaisePropertyChanged(nameof(Options));
        this.RaisePropertyChanged(nameof(SelectedOption));
    }

    public string[] Configurations => Installation.Names;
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
    public bool IsRunning => _phase == Phase.Running;
    public bool IsBusy => TestingNow || BlockInput;
    public bool BlockInput => !TestingNow && _phase is Phase.Starting or Phase.Stopping;
    public bool CanToggle => !TestingNow && (IsRunning || (CanSelect && Array.IndexOf(Configurations, Configuration) >= 0));
    public bool CanSelect => !TestingNow && _phase == Phase.Off && Installation.Connected && Installation.CanEdit && Installation.EngineFree;
    public string ActionName => IsRunning ? "Остановить сессию" : "Запустить выбранную конфигурацию";
    public string SelectionHint => CanSelect ? "Выбрать конфигурацию" : "Сначала остановите текущую сессию";
    public string Status => TestingNow ? "Тестирование" : _phase switch
    {
        Phase.Starting => "Ожидание подтверждения и запуска…",
        Phase.Running => "Ядро запущено",
        Phase.Stopping => "Остановка…",
        _ => "Выключено"
    };

    public string Notice => _notice;
    public bool HasNotice => _notice.Length > 0;
    public ICommand ShowAchievements { get; }
    public string Sessions => _count.ToString();
    public string LastSession { get; private set; } = "—";
    public string Total => Format(_completed + _session.Elapsed);
    public string Clock => Format(_session.Elapsed);
    private static string Format(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    internal HomeViewModel(Action<SectionViewModel> navigate, ICommand showAchievements, InstallationViewModel installation)
        : base("Главная", "Управление сессией Zapret", navigate)
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Configuration))
                this.RaisePropertyChanged(nameof(SelectedOption));
        };
        ShowAchievements = showAchievements;
        Installation = installation;
        LoadLedger();
        Installation.Updated += UpdateCatalog;
        Installation.ModeChanged += Refresh;
        TogglePower = ReactiveCommand.CreateFromTask(ToggleAsync);
        Restart = ReactiveCommand.CreateFromTask(RestartAsync);
        _timer.Tick += (_, _) =>
        {
            if (IsRunning && _host?.Ended == true)
                Finish("Ядро завершилось вне ZapGui. Проверьте состояние в настройках.");
            else
            {
                if (IsRunning && CheckStopTimer(Environment.TickCount64)) return;
                if (IsRunning) RecordTime();
                RefreshTimes();
            }
        };
    }

    private void UpdateCatalog()
    {
        _configuration = ConfigurationHistory.Restore(Installation.Catalog, out var failed);
        if (!Profiles.Load(Installation.Catalog))
            Toast.Show("История недоступна", "Файл с названиями и историей не удалось прочитать.", warning: true);
        UpdateOptions();
        if (failed)
            Toast.Show("Не удалось восстановить выбор", "Выбрана первая доступная конфигурация.", warning: true);
        this.RaisePropertyChanged(nameof(Configurations));
        this.RaisePropertyChanged(nameof(Configuration));
        Refresh();
    }

    private async Task ToggleAsync()
    {
        if (TestingNow) return;
        if (IsRunning) await StopAsync();
        else if (CanToggle) await StartAsync();
    }

    private async Task RestartAsync()
    {
        if (TestingNow || !IsRunning) return;
        if (await StopAsync(true)) await StartAsync(true);
    }

    internal async Task<bool> SwitchAsync(string previous, string target)
    {
        if (TestingNow || !IsRunning || Configuration != previous || target == previous ||
            Array.IndexOf(Configurations, target) < 0) return false;
        Log("switch");
        if (!await StopAsync(true)) return false;
        _configuration = target;
        this.RaisePropertyChanged(nameof(Configuration));
        await StartAsync();
        return !IsRunning;
    }

    internal async Task RestoreAsync(string previous)
    {
        if (!CanSelect || Array.IndexOf(Configurations, previous) < 0) return;
        Log("restore");
        Configuration = previous;
        await StartAsync();
    }

    private async Task StartAsync(bool restarting = false)
    {
        var build = Installation.Catalog;
        if (build == null)
        {
            Finish("Папка сборки недоступна.");
            return;
        }
        var config = Configuration;
        var root = Installation.Folder;
        Log(restarting ? "restart" : "request");
        Change(Phase.Starting);
        try
        {
            _host = new SessionHost();
            await _host.StartAsync(root, config);
            _count++;
            _session.Restart();
            BeginRecord(config);
            Change(Phase.Running);
            Log("running");
            _timer.Start();
            var recorded = Profiles.Record(config);
            var saved = ConfigurationHistory.Save(build, config);
            if (!recorded || !saved) Log("saveFailed");
            if (recorded) HistoryChanged?.Invoke();
            if (!recorded)
                Toast.Show("Сессия запущена", saved ? "История не сохранена." : "История и выбор не сохранены.", warning: true);
            else if (saved)
                Toast.Show(restarting ? "Сессия перезапущена" : "Сессия запущена",
                    config.ToUpperInvariant(), success: true);
            else
                Toast.Show("Сессия запущена", "Не удалось сохранить выбор на диске.", warning: true);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Finish("Запрос прав администратора отменён.");
        }
        catch (Exception ex) { Finish(ex.Message); }
    }

    internal async Task<bool> PrepareTrayExitAsync()
    {
        if (IsBusy) return false;
        return !IsRunning || await StopAsync();
    }

    private async Task<bool> StopAsync(bool restart = false)
    {
        if (_host == null) return false;
        Change(Phase.Stopping);
        try
        {
            await _host.StopAsync();
            Finish("", restart);
            return true;
        }
        catch (Exception ex)
        {
            Finish(ex.Message);
            return false;
        }
    }

    private void Finish(string notice, bool restart = false)
    {
        _timer.Stop();
        if (TimerActive) SetStopTimer(0);
        _host?.Dispose();
        _host = null;
        _session.Stop();
        RecordTime(done: true);
        if (_session.Elapsed > TimeSpan.Zero)
        {
            LastSession = Format(_session.Elapsed);
            this.RaisePropertyChanged(nameof(LastSession));
        }
        _completed += _session.Elapsed;
        _session.Reset();
        var cancelled = notice is "Запуск отменён." or "Запрос прав администратора отменён.";
        Log(cancelled ? "cancelled" : notice.Length == 0 ? "stopped" :
            _phase == Phase.Stopping ? "stopFailed" : _phase == Phase.Running ? "ended" : "startFailed");
        Change(restart ? Phase.Starting : Phase.Off, cancelled ? "" : notice);
        if (restart) return;
        if (cancelled)
            Toast.Show("Запуск отменён", "Предыдущий сохранённый выбор не изменён.");
        else if (notice.Length > 0)
            Toast.Show("Проверьте состояние сессии", notice, warning: true);
        else
            Toast.Show("Сессия остановлена", $"Время работы · {LastSession}");
    }

    private void Change(Phase phase, string notice = "")
    {
        if (phase is Phase.Starting or Phase.Stopping) Toast.Hide();
        _phase = phase;
        _notice = notice;
        Installation.SetLocked(TestingNow || phase != Phase.Off);
        Refresh();
    }

    private void Refresh()
    {
        this.RaisePropertyChanged(nameof(IsRunning));
        this.RaisePropertyChanged(nameof(IsBusy));
        this.RaisePropertyChanged(nameof(BlockInput));
        this.RaisePropertyChanged(nameof(CanToggle));
        this.RaisePropertyChanged(nameof(CanSelect));
        this.RaisePropertyChanged(nameof(Status));
        this.RaisePropertyChanged(nameof(ActionName));
        this.RaisePropertyChanged(nameof(SelectionHint));
        this.RaisePropertyChanged(nameof(Sessions));
        this.RaisePropertyChanged(nameof(Notice));
        this.RaisePropertyChanged(nameof(HasNotice));
        RefreshTimes();
    }

    private void RefreshTimes()
    {
        this.RaisePropertyChanged(nameof(Clock));
        this.RaisePropertyChanged(nameof(Total));
    }
}
