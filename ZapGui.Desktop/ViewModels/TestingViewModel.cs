using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed class TestChoice : ViewModelBase
{
    private bool _marked;
    public string Name { get; }
    public string Label { get; }
    public bool Marked
    {
        get => _marked;
        set => this.RaiseAndSetIfChanged(ref _marked, value);
    }
    internal TestChoice(HomeViewModel.Option option)
    {
        Name = option.FileName;
        Label = option.FileName == option.Label ? option.Label : $"{option.Label} · {option.FileName}";
    }
}

public sealed class TestingViewModel : SectionViewModel
{
    private readonly HomeViewModel _home;
    private readonly Stopwatch _watch = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private CancellationTokenSource? _cancel;
    private string _network = "";
    private string _key = "";
    private string _profile = "Дом";
    private string _mode = "quick";
    private bool _confirm;
    private bool _restoring;
    private int _done;
    private int _total;
    private string _message = "";
    private ProbeScore[] _saved = [];
    private ProbeScore? _best;
    private ProbeScore? _live;
    private int _checking = -1;
    private ProbeScore? FocusRow => Running ? _live : _best ??
        Results.FirstOrDefault(r => r.Name == _home.Configuration) ?? Results.FirstOrDefault();
    public string ServiceTitle => FocusRow is { } row
        ? (Running ? "Сейчас · " : _best != null ? "Лучший результат · " : "Замер · ") + row.Name +
          (Running ? "" : "   ·   " + row.Date)
        : "Доступность сервисов";
    public SiteReading YouTube => SiteReading.From(FocusRow?.Samples ?? [], 0, Running && _checking == 0);
    public SiteReading Discord => SiteReading.From(FocusRow?.Samples ?? [], 1, Running && _checking == 1);
    public SiteReading ControlSite => SiteReading.From(FocusRow?.Samples ?? [], 2, Running && _checking == 2);
    public string ReportText { get; private set; } = "";
    public ICommand ReadReport { get; }
    public bool ShowReport => ReportText.Length > 0;

    private void LoadReport()
    {
        if (!Idle || Missing) return;
        ReportText = FlowsealReport.Latest(_home.Installation.Folder, _home.Configuration);
        this.RaisePropertyChanged(nameof(ReportText));
        this.RaisePropertyChanged(nameof(ShowReport));
    }

    public TestChoice[] Choices { get; private set; } = [];
    public ProbeScore[] Results { get; private set; } = [];
    public ICommand RefreshNetwork { get; }
    public ICommand SetMode { get; }
    public ICommand Start { get; }
    public ICommand Cancel { get; }
    public ICommand Accept { get; }
    public ICommand ApplyBest { get; }
    public ICommand Settings => _home.Installation.Open;
    public bool Running => _cancel != null;
    public bool Idle => !Running && !_confirm;
    public bool Confirming => _confirm;
    public bool Quick => _mode == "quick";
    public bool Full => _mode == "full";
    public bool Custom => _mode == "custom";
    public bool Missing => !_home.Installation.Connected;
    public bool CanStart => Idle && _key.Length > 0 && _home.CanToggle && _network != "" && !string.IsNullOrWhiteSpace(Profile) && Selected().Length > 0;
    public bool CanCancel => Running && !_restoring && _cancel?.IsCancellationRequested == false;
    public bool HasResults => Results.Length > 0;
    public bool Recommended => _best != null && Idle;
    public bool CanApply => Recommended && _home.CanSelect;
    public string Recommendation => _best == null ? "" : "Лучший результат прогона · " + _best.Name;
    public string Message => _message;
    public bool HasMessage => _message.Length > 0;
    public string Network => _network == "" ? "Нет сетевого шлюза" : $"Сеть {_network[..6]}   ·   {_home.Installation.Summary}";
    public string Profile
    {
        get => _profile;
        set
        {
            if (!Idle || _profile == value) return;
            this.RaiseAndSetIfChanged(ref _profile, value ?? "");
            CheckProfile();
        }
    }
    public double Percent => _total == 0 ? 0 : 100.0 * _done / _total;
    private static string Time(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss");
    public string Progress => $"{_done} / {_total}   ·   {Percent:0}%   ·   {Time(_watch.Elapsed.TotalSeconds)}   ·   Осталось ≈ " +
        (_done == 0 ? "—" : Time(_watch.Elapsed.TotalSeconds * (_total - _done) / _done));
    public string Plan => Missing ? "Подключите сборку в настройках."
        : _home.Installation.ObservationOnly ? "Управление недоступно. Проверьте процессы в настройках."
        : _key == "" ? "Проверьте сеть, имя профиля и настройки фильтров."
        : Quick ? "Текущая · " + _home.Configuration : $"Выбрано: {Selected().Length} из {Choices.Length}";
    public string Warning => (_home.IsRunning && Selected().Any(n => n != _home.Configuration)
        ? "Текущая сессия прервётся. В конце подтвердите её восстановление. "
        : _home.IsRunning ? "Текущая сессия продолжит работать. " : "После теста ядро будет остановлено. ") +
        $"Запросов HTTPS: {Selected().Length * 6}. Для каждого нового запуска нужны разрешения Windows и ZapGui.";

    internal TestingViewModel(Action<SectionViewModel> navigate, HomeViewModel home)
        : base("Тестирование", "Сравнение конфигураций", navigate)
    {
        _home = home;
        ReadReport = ReactiveCommand.Create(LoadReport);
        RefreshNetwork = ReactiveCommand.Create(CheckProfile);
        SetMode = ReactiveCommand.Create<string>(mode =>
        {
            if (!Idle) return;
            _mode = mode;
            Notify();
        });
        Start = ReactiveCommand.Create(() =>
        {
            CheckProfile();
            if (!CanStart) return;
            _confirm = true;
            Notify();
        });
        Cancel = ReactiveCommand.Create(RequestCancel);
        Accept = ReactiveCommand.CreateFromTask(RunAsync);
        ApplyBest = ReactiveCommand.Create(() =>
        {
            CheckProfile();
            if (!CanApply || _best == null) return;
            home.Configuration = _best.Name;
            home.Open.Execute(null);
        });
        _timer.Tick += (_, _) => this.RaisePropertyChanged(nameof(Progress));
        home.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HomeViewModel.Configuration)) ReportText = "";
            if (e.PropertyName == nameof(HomeViewModel.Options)) Rebuild();
            if (e.PropertyName is nameof(HomeViewModel.Configuration) or nameof(HomeViewModel.CanSelect)
                or nameof(HomeViewModel.IsRunning) or nameof(HomeViewModel.CanToggle))
            {
                if (!Running) _confirm = false;
                Notify();
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsActive) && !IsActive && !Running) { _confirm = false; Notify(); }
        };
        Rebuild();
    }

    private void Rebuild()
    {
        ReportText = "";
        var marked = Choices.Where(x => x.Marked).Select(x => x.Name).ToHashSet();
        Choices = _home.Options.Select(x => new TestChoice(x) { Marked = marked.Contains(x.FileName) }).ToArray();
        foreach (var row in Choices) row.PropertyChanged += (_, _) => Notify();
        this.RaisePropertyChanged(nameof(Choices));
        CheckProfile();
    }

    private string[] Selected() => Quick ? Choices.Where(c => c.Name == _home.Configuration).Select(c => c.Name).ToArray()
        : Choices.Where(c => Full || c.Marked).OrderByDescending(c => c.Name == _home.Configuration).Select(c => c.Name).ToArray();

    private string CurrentKey() => _network == "" || string.IsNullOrWhiteSpace(Profile) ? "" :
        ProbeService.Key(_home.Installation.Catalog, _network + "|" + Profile.Trim().ToUpperInvariant());

    internal void CheckProfile()
    {
        if (Running) return;
        _network = ProbeService.Network();
        var key = CurrentKey();
        if (key != _key)
        {
            _key = key;
            ReportText = "";
            _best = null;
            _message = "";
            try { _saved = ProbeService.Load(key).Where(r => _home.Configurations.Contains(r.Name)).ToArray(); }
            catch (Exception) { _saved = []; _message = "Не удалось прочитать историю проверок."; }
            Results = _saved;
            _home.PublishScores(_saved);
            if (_saved.Length > 0) _message = "Последние завершённые замеры. Даты указаны в таблице.";
        }
        Notify();
    }

    internal void RequestCancel()
    {
        if (_restoring) return;
        _confirm = false;
        _cancel?.Cancel();
        if (Running) _message = "Отмена… Если открыто окно запуска, отклоните запрос.";
        Notify();
    }

    private void Notify()
    {
        foreach (var property in new[] { nameof(Idle), nameof(Confirming), nameof(Running), nameof(CanStart),
            nameof(CanCancel), nameof(Plan), nameof(Warning), nameof(Quick), nameof(Full), nameof(Custom),
            nameof(Missing), nameof(Percent), nameof(Progress), nameof(Message), nameof(HasMessage),
            nameof(ServiceTitle), nameof(YouTube), nameof(Discord), nameof(ControlSite), nameof(ShowReport), nameof(Network), nameof(Results), nameof(HasResults), nameof(Recommended), nameof(CanApply), nameof(Recommendation) })
            this.RaisePropertyChanged(property);
    }

    private async Task RunAsync()
    {
        if (!_confirm || Running) return;
        _confirm = false;
        var names = Selected();
        if (!CanStart || ProbeService.Network() != _network || CurrentKey() != _key)
        {
            CheckProfile();
            _message = "Условия изменились. Проверьте профиль и повторите запуск.";
            Notify();
            return;
        }
        using var source = new CancellationTokenSource();
        _cancel = source;
        if (!_home.BeginTests()) { _cancel = null; Notify(); return; }
        var token = source.Token;
        var wasRunning = _home.IsRunning;
        var paused = false;
        var finished = false;
        var networkChanged = false;
        var rows = new List<ProbeScore>();
        var current = "";
        var samples = new List<int>();
        _best = null;
        _done = 0;
        _total = names.Length * ProbeScore.Total;
        _live = null;
        _checking = -1;
        Results = [];
        _watch.Restart();
        _timer.Start();
        try
        {
            _home.Log("testing");
            Notify();
            foreach (var name in names)
            {
                token.ThrowIfCancellationRequested();
                if (_network != ProbeService.Network() || CurrentKey() != _key)
                {
                    networkChanged = true;
                    throw new InvalidOperationException("Сеть изменилась.");
                }
                current = name;
                samples.Clear();
                _live = new ProbeScore(name, [], DateTimeOffset.UtcNow);
                _message = $"Проверка · {name}";
                Notify();
                if (wasRunning && !paused && name != _home.Configuration)
                {
                    if (!_home.ManagedAlive) throw new InvalidOperationException("Исходная сессия завершилась.");
                    paused = true;
                    await _home.PauseForTests();
                }
                token.ThrowIfCancellationRequested();
                using var temporary = wasRunning && !paused ? null : new SessionHost();
                try
                {
                    if (temporary != null)
                    {
                        _message = $"Подтвердите запуск · {name}";
                        Notify();
                        await temporary.StartAsync(_home.Installation.Folder, name);
                        await Task.Delay(800, token);
                    }
                    for (var i = 0; i < ProbeScore.Total; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        if (temporary?.Ended ?? !_home.ManagedAlive) throw new InvalidOperationException("Ядро завершилось во время замера.");
                        _checking = i % 3;
                        var host = ProbeService.Hosts[i % ProbeService.Hosts.Length];
                        _message = $"{name}   ·   {host}   ·   {i + 1}/6";
                        Notify();
                        var result = await ProbeService.Measure(host, token);
                        token.ThrowIfCancellationRequested();
                        if (temporary?.Ended ?? !_home.ManagedAlive) throw new InvalidOperationException("Ядро завершилось во время замера.");
                        samples.Add(result);
                        _live = new ProbeScore(name, samples.ToArray(), DateTimeOffset.UtcNow);
                        _checking = -1;
                        _done++;
                        Notify();
                    }
                }
                finally
                {
                    if (temporary != null) await temporary.StopAsync();
                }
                if (_network != ProbeService.Network() || CurrentKey() != _key)
                {
                    networkChanged = true;
                    throw new InvalidOperationException("Сеть изменилась. Повторите проверку.");
                }
                rows.Add(new ProbeScore(name, samples.ToArray(), DateTimeOffset.UtcNow));
                current = "";
                Results = ProbeScore.Rank(rows);
                Notify();
            }
            token.ThrowIfCancellationRequested();
            finished = true;
            _message = "Проверка завершена.";
        }
        catch (Exception ex)
        {
            var cancelled = token.IsCancellationRequested || ex is OperationCanceledException ||
                ex is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 } || ex.Message == "Запуск отменён.";
            _message = cancelled ? "Проверка отменена." : "Проверка прервана. " + ex.Message;
            _home.Log(cancelled ? "testCancel" : "testError");
            if (current != "" && samples.Count < 6)
                rows.Add(new ProbeScore(current, samples.ToArray(), DateTimeOffset.UtcNow));
        }
        finally
        {
            _checking = -1;
            _restoring = true;
            var summary = _message;
            if (paused) _message = "Подтвердите восстановление · " + _home.Configuration;
            Notify();
            try
            {
                await _home.EndTests(paused);
                if (paused) summary += " Исходная сессия восстановлена.";
            }
            catch (Exception)
            {
                summary += " Сессию восстановить не удалось. Проверьте главную.";
                _home.Log("testError");
            }
            _watch.Stop();
            _timer.Stop();
            _restoring = false;
            _cancel = null;
            _message = summary;
        }
        if (networkChanged || _network != ProbeService.Network() || CurrentKey() != _key)
        {
            CheckProfile();
            _message = "Сеть или фильтры изменились. Результаты этого прогона не сохранены.";
            Notify();
            return;
        }
        Results = ProbeScore.Rank(rows);
        if (finished)
        {
            _home.Log("tested");
            if (Full) _home.Rewards?.Sync(fullTest:true);
            if (names.Length == 1 && !rows[0].BothReady)
                _message += " Доступность обоих сайтов не подтверждена в двух кругах.";
            _best = names.Length > 1 ? ProbeScore.Best(rows) : null;
            if (names.Length > 1 && _best == null) _message += " Ни одна конфигурация не прошла обе проверки YouTube и Discord.";
            _saved = ProbeScore.Rank(rows.Concat(_saved.Where(old => !names.Contains(old.Name))));
            _home.PublishScores(_saved);
            try { ProbeService.Save(_key, _saved); }
            catch (Exception) { _message += " Не удалось сохранить результаты на диск."; }
        }
        else _message += " Предыдущие замеры сохранены.";
        Notify();
    }
}
