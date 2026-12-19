using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed class ConfigurationsViewModel : SectionViewModel
{
    private readonly HomeViewModel _home;
    private ConfigurationRow[] _all = [];
    private HashSet<string>? _favorites;
    private string _query = "";
    private bool _onlyFavorites;
    private enum PanelMode { Closed, Details, Switch, Restore }
    private PanelMode _mode;
    private int _sort;
    private string _target = "";
    private string _previous = "";
    private string _draft = "";
    public string Draft
    {
        get => _draft;
        set => this.RaiseAndSetIfChanged(ref _draft, value ?? "");
    }
    public bool DetailsVisible => _mode == PanelMode.Details;
    public bool CanRename => _home.Profiles.Available;
    public ICommand SaveName { get; }
    public ICommand ResetName { get; }
    public string Usage
    {
        get
        {
            if (!CanRename) return "История недоступна";
            var item = _home.Profiles.Get(_target);
            if (item.Recent.Length == 0) return "Пока нет записанных запусков";
            return $"Запусков: {item.Count}   ·   Последние запуски\n" +
                string.Join("\n", item.Recent.Select(time => time.ToLocalTime().ToString("dd.MM.yyyy   HH:mm:ss")));
        }
    }

    private void Rename(string value)
    {
        if (!DetailsVisible || !CanRename) return;
        var alias = value.Trim();
        if (alias.Equals(_target, StringComparison.OrdinalIgnoreCase)) alias = "";
        if (alias.Length > 40 || alias.Any(char.IsControl))
        {
            _home.Toast.Show("Проверьте название", "Введите до 40 символов без переносов строк.", warning: true);
            return;
        }
        if (alias.Length > 0 && _all.Any(r => r.Name != _target &&
            (alias.Equals(r.Name, StringComparison.OrdinalIgnoreCase) ||
             alias.Equals(r.Label, StringComparison.OrdinalIgnoreCase))))
        {
            _home.Toast.Show("Название занято", "Выберите другое название.", warning: true);
            return;
        }
        if (!_home.Profiles.Rename(_target, alias))
        {
            _home.Log("saveFailed");
            _home.Toast.Show("Название не сохранено", "Проверьте доступ к папке данных ZapGui.", warning: true);
            return;
        }
        Draft = alias;
        _home.Log(alias.Length == 0 ? "reset" : "rename");
        _home.UpdateOptions();
        foreach (var row in _all) row.Refresh();
        this.RaisePropertyChanged(nameof(PanelTitle));
        Apply();
        _home.Toast.Show(alias.Length == 0 ? "Исходное имя восстановлено" : "Название сохранено",
            _home.Profiles.Label(_target), success: true);
    }

    public ICommand CycleSort { get; }
    public ICommand Dismiss { get; }
    public ICommand Confirm { get; }
    public string SortText => _sort switch
    {
        1 => "Название ↓",
        2 => "Сначала избранные",
        3 => "Недавние",
        4 => "Частые",
        _ => "Название ↑"
    };
    public bool PanelVisible => _mode != PanelMode.Closed;
    public bool NeedsAction => _mode is PanelMode.Switch or PanelMode.Restore;
    public bool ListEnabled => !NeedsAction;
    public bool ActionEnabled => _mode == PanelMode.Restore ? _home.CanSelect
        : _mode == PanelMode.Switch && _home.IsRunning && _home.Configuration == _previous;
    public string ConfirmText => _mode == PanelMode.Restore ? "Восстановить" : "Переключить";
    public string CloseText => NeedsAction ? "Отмена" : "Закрыть";
    public string PanelTitle => _mode switch
    {
        PanelMode.Switch => $"Переключиться на {_target}?",
        PanelMode.Restore => $"Вернуться к {_previous}?",
        _ => _home.Profiles.Label(_target)
    };
    public string PanelBody => _mode switch
    {
        PanelMode.Switch => $"Сессия {_previous} завершится. Затем ZapGui запросит подтверждение запуска {_target}.",
        PanelMode.Restore => $"Запуск {_target} не состоялся. Можно снова запустить {_previous} с подтверждением.",
        _ => $"{Installation.Summary}\n{System.IO.Path.Combine(Installation.Folder, _target + ".bat")}\n" +
            (_home.Configuration == _target ? (_home.IsRunning ? "Активна" : "Выбрана") : "Не выбрана") +
            (_favorites?.Contains(_target) == true ? "  ·  В избранном" : "")
    };

    private void Display(PanelMode mode)
    {
        _mode = mode;
        this.RaisePropertyChanged(nameof(DetailsVisible));
        this.RaisePropertyChanged(nameof(CanRename));
        this.RaisePropertyChanged(nameof(Usage));
        this.RaisePropertyChanged(nameof(PanelVisible));
        this.RaisePropertyChanged(nameof(NeedsAction));
        this.RaisePropertyChanged(nameof(ListEnabled));
        this.RaisePropertyChanged(nameof(ActionEnabled));
        this.RaisePropertyChanged(nameof(PanelTitle));
        this.RaisePropertyChanged(nameof(PanelBody));
        this.RaisePropertyChanged(nameof(ConfirmText));
        this.RaisePropertyChanged(nameof(CloseText));
    }

    private void InspectRow(ConfigurationRow row, bool switching)
    {
        if (NeedsAction || !_all.Contains(row)) return;
        _target = row.Name;
        Draft = _home.Profiles.Get(_target).Alias;
        _previous = _home.Configuration;
        Display(switching ? PanelMode.Switch : PanelMode.Details);
    }

    private async System.Threading.Tasks.Task ConfirmAsync()
    {
        if (!ActionEnabled) return;
        var previous = _previous;
        var target = _target;
        var restore = _mode == PanelMode.Restore;
        Display(PanelMode.Closed);
        if (restore)
            await _home.RestoreAsync(previous);
        else if (await _home.SwitchAsync(previous, target))
            Display(PanelMode.Restore);
    }

    public InstallationViewModel Installation => _home.Installation;
    public ConfigurationRow[] Rows { get; private set; } = [];
    public bool Empty => Rows.Length == 0;
    public string Count => $"{Rows.Length} из {_all.Length}";
    public string EmptyText => !Installation.Connected ? "Выберите папку Zapret в настройках."
        : _all.Length == 0 ? "В сборке нет доступных конфигураций."
        : _onlyFavorites && Query.Trim().Length == 0 ? "Нажмите ☆ рядом с названием, чтобы добавить конфигурацию."
        : "По вашему запросу ничего не найдено.";
    public string Hint => Installation.ObservationOnly ? Installation.ProcessStatus
        : _home.IsRunning ? "Переключение завершит текущую сессию после подтверждения."
        : "Выбор синхронизирован с главной. Задержка — медиана времени ответа HTTPS.";
    public ICommand Filter { get; }
    public string FilterText => _onlyFavorites ? "★ Избранное" : "☆ Избранное";
    public bool NoQuery => _query.Length == 0;
    public string Query
    {
        get => _query;
        set
        {
            this.RaiseAndSetIfChanged(ref _query, value ?? "");
            this.RaisePropertyChanged(nameof(NoQuery));
            Apply();
        }
    }

    internal ConfigurationsViewModel(Action<SectionViewModel> navigate, HomeViewModel home)
        : base("Конфигурации", "Выбор и запуск конфигураций", navigate)
    {
        _home = home;
        SaveName = ReactiveCommand.Create(() => Rename(Draft));
        ResetName = ReactiveCommand.Create(() => Rename(""));
        home.ScoresChanged += () =>
        {
            foreach (var row in _all) row.Refresh();
        };
        home.HistoryChanged += () =>
        {
            this.RaisePropertyChanged(nameof(Usage));
            if (_sort >= 3) Apply();
        };
        CycleSort = ReactiveCommand.Create(() =>
        {
            _sort = (_sort + 1) % 5;
            this.RaisePropertyChanged(nameof(SortText));
            Apply();
        });
        Dismiss = ReactiveCommand.Create(() => Display(PanelMode.Closed));
        Confirm = ReactiveCommand.CreateFromTask(ConfirmAsync);
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsActive) && !IsActive) Display(PanelMode.Closed);
        };
        Filter = ReactiveCommand.Create(() =>
        {
            _onlyFavorites = !_onlyFavorites;
            this.RaisePropertyChanged(nameof(FilterText));
            Apply();
        });
        Installation.Updated += Reload;
        Installation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Installation.ProcessStatus))
                this.RaisePropertyChanged(nameof(Hint));
        };
        home.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(HomeViewModel.Configuration) or nameof(HomeViewModel.CanSelect)
                or nameof(HomeViewModel.IsRunning) or nameof(HomeViewModel.IsBusy))
            {
                foreach (var row in _all) row.Refresh();
                if (_mode == PanelMode.Switch && !home.IsRunning) Display(PanelMode.Closed);
                this.RaisePropertyChanged(nameof(ActionEnabled));
                this.RaisePropertyChanged(nameof(PanelBody));
                this.RaisePropertyChanged(nameof(Hint));
            }
        };
        Reload();
    }

    private void Reload()
    {
        Display(PanelMode.Closed);
        _favorites = null;
        try
        {
            if (Installation.Catalog is { } build) _favorites = ConfigurationFavorites.Load(build);
        }
        catch (Exception)
        {
            _home.Log("saveFailed");
            _home.Toast.Show("Избранное недоступно", "Проверьте файл избранного и повторите проверку папки.", warning: true);
        }
        _all = Installation.Names.Select(name => new ConfigurationRow(name, _home,
            _favorites?.Contains(name) == true, _favorites != null, ToggleFavorite, InspectRow)).ToArray();
        Apply();
    }

    private void ToggleFavorite(ConfigurationRow row)
    {
        if (_favorites == null || Installation.Catalog is not { } build || !_all.Contains(row)) return;
        var next = new HashSet<string>(_favorites, StringComparer.OrdinalIgnoreCase);
        if (!next.Add(row.Name)) next.Remove(row.Name);
        try
        {
            ConfigurationFavorites.Save(build, next);
        }
        catch (Exception)
        {
            _home.Log("saveFailed");
            _home.Toast.Show("Избранное не сохранено", "Проверьте доступ к папке данных ZapGui.", warning: true);
            return;
        }
        _home.Log(next.Contains(row.Name) ? "star" : "unstar");
        _favorites = next;
        row.SetFavorite(next.Contains(row.Name));
        this.RaisePropertyChanged(nameof(PanelBody));
        if (_onlyFavorites || _sort == 2) Apply();
    }

    private void Apply()
    {
        var q = Query.Trim();
        var filtered = _all.Where(r => (!_onlyFavorites || r.Favorite)
            && (r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.Label.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(r => System.Text.RegularExpressions.Regex.Replace(r.Label, @"\d+", m => m.Value.PadLeft(10, '0')),
                StringComparer.OrdinalIgnoreCase).AsEnumerable();
        Rows = (_sort switch
        {
            1 => filtered.Reverse(),
            2 => filtered.OrderByDescending(r => r.Favorite),
            3 => filtered.OrderByDescending(r => _home.Profiles.Get(r.Name).Recent.FirstOrDefault()),
            4 => filtered.OrderByDescending(r => _home.Profiles.Get(r.Name).Count),
            _ => filtered
        }).ToArray();
        this.RaisePropertyChanged(nameof(Rows));
        this.RaisePropertyChanged(nameof(Count));
        this.RaisePropertyChanged(nameof(Empty));
        this.RaisePropertyChanged(nameof(EmptyText));
        this.RaisePropertyChanged(nameof(Hint));
    }
}

public sealed class ConfigurationRow : ViewModelBase
{
    private readonly HomeViewModel _home;
    public string Name { get; }
    public string Label => _home.Profiles.Label(Name);
    public string Rate => _home.ScoreFor(Name)?.Rate ?? "—";
    public string Delay => _home.ScoreFor(Name)?.Delay ?? "—";
    public string Measured => _home.ScoreFor(Name)?.Date ?? "Нет измерений в этом профиле";
    public bool HasAlias => Label != Name;
    public bool Favorite { get; private set; }
    public bool CanStar { get; }
    public string Star => Favorite ? "★" : "☆";
    public string StarHint => Favorite ? "Убрать из избранного" : "Добавить в избранное";
    public bool Selected => _home.Configuration == Name;
    public bool Active => Selected && _home.IsRunning;
    public bool CanSelect => _home.CanSelect;
    public bool CanRun => !_home.IsBusy && (_home.IsRunning || CanSelect);
    public string ActionText => Active ? "Остановить" : _home.IsRunning ? "Сменить" : "Запустить";
    public ICommand ToggleStar { get; }
    public ICommand Select { get; }
    public ICommand Inspect { get; }
    public ICommand Run { get; }

    internal ConfigurationRow(string name, HomeViewModel home, bool favorite, bool canStar,
        Action<ConfigurationRow> toggle, Action<ConfigurationRow, bool> inspect)
    {
        Name = name;
        _home = home;
        Favorite = favorite;
        CanStar = canStar;
        Inspect = ReactiveCommand.Create(() => inspect(this, false));
        ToggleStar = ReactiveCommand.Create(() => toggle(this));
        Select = ReactiveCommand.Create(() => { if (CanSelect) home.Configuration = Name; });
        Run = ReactiveCommand.Create(() =>
        {
            if (!CanRun) return;
            if (home.IsRunning && !Active)
            {
                inspect(this, true);
                return;
            }
            if (!Active) home.Configuration = Name;
            if (Selected && home.CanToggle && home.TogglePower.CanExecute(null))
                home.TogglePower.Execute(null);
        });
    }

    internal void SetFavorite(bool value)
    {
        Favorite = value;
        this.RaisePropertyChanged(nameof(Favorite));
        this.RaisePropertyChanged(nameof(Star));
        this.RaisePropertyChanged(nameof(StarHint));
    }

    internal void Refresh()
    {
        this.RaisePropertyChanged(nameof(Label));
        this.RaisePropertyChanged(nameof(HasAlias));
        this.RaisePropertyChanged(nameof(Rate));
        this.RaisePropertyChanged(nameof(Delay));
        this.RaisePropertyChanged(nameof(Measured));
        this.RaisePropertyChanged(nameof(Selected));
        this.RaisePropertyChanged(nameof(Active));
        this.RaisePropertyChanged(nameof(CanSelect));
        this.RaisePropertyChanged(nameof(CanRun));
        this.RaisePropertyChanged(nameof(ActionText));
    }
}
