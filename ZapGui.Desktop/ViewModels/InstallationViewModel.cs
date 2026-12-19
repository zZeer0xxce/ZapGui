using System;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class InstallationViewModel : SectionViewModel
{
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(2) };
    private int _pollVersion;
    private int _readingVersion = -1;
    private bool _rechecking;
    private EngineSnapshot _snapshot = EngineSnapshot.Pending;

    public string ProcessStatus => _rechecking ? "Проверка процессов…" : _locked && _snapshot.Matched
        ? "Ядро выбранной сборки активно" : _snapshot.Status;
    public string ProcessDetails => _snapshot.Details;
    public string ProcessClock => _snapshot.Clock;
    public bool ProcessMatched => _snapshot.Matched;
    public bool EngineFree => _snapshot.Free;
    public bool ShowControls => _locked || _rechecking || EngineFree;
    public bool ObservationOnly => !ShowControls;

    internal event Action? ModeChanged;

    private void Publish(EngineSnapshot next)
    {
        if (!_rechecking && next == _snapshot) return;
        var wasRechecking = _rechecking;
        _rechecking = false;
        var changed = wasRechecking || next.Free != _snapshot.Free;
        if (!_busy && !_locked && next != EngineSnapshot.Pending && changed)
        {
            if (!next.Free) Log(next.Matched ? "observing" : "blocked");
            else if (!wasRechecking) Log("free");
        }
        _snapshot = next;
        this.RaisePropertyChanged(nameof(ProcessStatus));
        this.RaisePropertyChanged(nameof(ProcessDetails));
        this.RaisePropertyChanged(nameof(ProcessClock));
        this.RaisePropertyChanged(nameof(ProcessMatched));
        this.RaisePropertyChanged(nameof(ShowControls));
        this.RaisePropertyChanged(nameof(ObservationOnly));
        if (wasRechecking) this.RaisePropertyChanged(nameof(CanEdit));
        if (changed) ModeChanged?.Invoke();
        this.RaisePropertyChanged(nameof(CanSwitchBuild));
    }

    private async Task PollAsync()
    {
        var version = _pollVersion;
        if (_readingVersion == version || _busy || _catalog is not { } catalog) return;
        _readingVersion = version;
        bool IsCurrent() => version == _pollVersion && ReferenceEquals(_catalog, catalog) && !_busy;
        try
        {
            var result = await Task.Run(() => EngineMonitor.Read(catalog));
            if (IsCurrent() && _rechecking && result.Matched)
            {
                await Task.Delay(200);
                if (!IsCurrent()) return;
                result = await Task.Run(() => EngineMonitor.Read(catalog));
            }
            if (IsCurrent()) Publish(result);
        }
        catch (Exception ex)
        {
            if (IsCurrent())
                Publish(EngineSnapshot.Failure(ex.Message));
        }
        finally
        {
            if (_readingVersion == version) _readingVersion = -1;
        }
    }

    private BuildCatalog? _catalog;
    private bool _busy;
    private bool _locked;
    private string _message = "";

    internal BuildCatalog? Catalog => _catalog;
    private bool _trayReady;
    private bool _closeToTray = TrayPreference.Load();
    internal Action? HideRequested { get; set; }
    public ICommand HideToTray { get; }
    public bool TrayReady
    {
        get => _trayReady;
        internal set => this.RaiseAndSetIfChanged(ref _trayReady, value);
    }
    public bool CloseToTray
    {
        get => _closeToTray;
        set
        {
            if (value == _closeToTray) return;
            if (!TrayPreference.Save(value))
            {
                Report("Не удалось сохранить настройку трея.");
                this.RaisePropertyChanged(nameof(CloseToTray));
                return;
            }
            this.RaiseAndSetIfChanged(ref _closeToTray, value);
        }
    }

    public bool Connected => _catalog != null;
    public bool Missing => !Connected;
    public bool CanEdit => !_busy && !_locked && !_rechecking;
    public string Folder => _catalog?.Root ?? "Папка не выбрана";
    public string Summary => _catalog is { } c
        ? $"Zapret {c.Version}  ·  {c.Engine}  ·  Конфигураций: {c.Names.Length}"
        : "Zapret не подключён";
    public string Message => _locked ? "Для смены папки остановите сессию." : _message;
    public string[] Names => _catalog?.Names ?? Array.Empty<string>();
    public ServiceOptionsViewModel Filters { get; }
    public ICommand Rescan { get; }
    internal event Action? Updated;
    internal Action<string> Log { get; set; } = _ => { };

    internal InstallationViewModel(Action<SectionViewModel> navigate)
        : base("Настройки", "Папка Zapret", navigate)
    {
        Filters = new ServiceOptionsViewModel(this);
        InitUpdates();
        _poll.Tick += async (_, _) => await PollAsync();
        HideToTray = ReactiveCommand.Create(() => { if (TrayReady) HideRequested?.Invoke(); });
        Rescan = ReactiveCommand.CreateFromTask(() => LoadAsync(null));
    }

    internal void SetLocked(bool value)
    {
        if (_locked == value) return;
        _locked = value;
        _pollVersion++;
        _rechecking = !value && Connected;
        this.RaisePropertyChanged(nameof(ShowControls));
        this.RaisePropertyChanged(nameof(ObservationOnly));
        this.RaisePropertyChanged(nameof(ProcessStatus));
        Notify();
        if (_rechecking) _ = PollAsync();
    }

    internal void Report(string message)
    {
        Log("folderDialog");
        _message = message;
        this.RaisePropertyChanged(nameof(Message));
    }

    internal async Task LoadAsync(string? path)
    {
        if (!CanEdit) return;
        Log("scan");
        _busy = true;
        _pollVersion++;
        _poll.Stop();
        Publish(EngineSnapshot.Pending);
        _message = "Проверка папки…";
        Notify();
        try
        {
            _catalog = await Task.Run(() =>
            {
                if (path == null) return BuildCatalog.Restore();
                var found = BuildCatalog.Inspect(path);
                found.Save();
                return found;
            });
            Log(Connected ? "connected" : "missing");
            _message = Connected ? "Основные файлы найдены. Запуск доступен на главной для проверенных файлов."
                : "Выберите папку, в которой находятся service.bat и bin.";
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException
            or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException
            or NotSupportedException or System.Security.SecurityException)
        {
            if (path == null || string.Equals(path, _catalog?.Root, StringComparison.OrdinalIgnoreCase))
                _catalog = null;
            Log("invalid");
            _message = ex.Message + (Connected ? " Сохранена прежняя сборка." : "");
        }
        finally
        {
            _busy = false;
            Notify();
            Updated?.Invoke();
            if (Connected && !Avalonia.Controls.Design.IsDesignMode)
            {
                _poll.Start();
                await PollAsync();
            }
        }
    }

    private void Notify()
    {
        this.RaisePropertyChanged(nameof(CanEdit));
        this.RaisePropertyChanged(nameof(Connected));
        this.RaisePropertyChanged(nameof(Missing));
        this.RaisePropertyChanged(nameof(Folder));
        this.RaisePropertyChanged(nameof(Summary));
        this.RaisePropertyChanged(nameof(Message));
        this.RaisePropertyChanged(nameof(Names));
        this.RaisePropertyChanged(nameof(CanSwitchBuild));
    }
}
