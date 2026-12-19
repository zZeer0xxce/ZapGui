using System;
using System.IO;
using System.Collections.Generic;
using System.Windows.Input;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed class ServiceOptionsViewModel : ViewModelBase
{
    private readonly InstallationViewModel _owner;
    private ServiceOptions? _current;
    private ServiceOptions? _previous;
    private string _game = "disabled", _ip = "none", _youtube = "disabled";
    private string _tcp = "", _udp = "";
    private bool _updates;
    private string _notice = "";
    private string _pending = "";
    public string Tcp { get => _tcp; set { this.RaiseAndSetIfChanged(ref _tcp, value ?? ""); Changed(); } }
    public string Udp { get => _udp; set { this.RaiseAndSetIfChanged(ref _udp, value ?? ""); Changed(); } }
    public bool Updates { get => _updates; set { this.RaiseAndSetIfChanged(ref _updates, value); Changed(); } }
    public bool GameOff => _game == "disabled";
    public bool GameAll => _game == "all";
    public bool GameTcp => _game == "tcp";
    public bool GameUdp => _game == "udp";
    public bool TcpActive => GameTcp || GameAll;
    public bool UdpActive => GameUdp || GameAll;
    public string GameHint => GameOff ? "Игровой фильтр выключен. Оба диапазона сохранены."
        : GameAll ? "Используются оба диапазона. Пример ввода — 443,5000-5100."
        : GameTcp ? "Применяются только порты TCP. Сохранённый диапазон UDP не изменится."
        : "Применяются только порты UDP. Сохранённый диапазон TCP не изменится.";
    private static string ErrorFor(string value)
    {
        try { ServiceOptions.Range(value); return ""; }
        catch (InvalidDataException e) { return e.Message; }
    }
    public string TcpError => _current != null && TcpActive ? ErrorFor(Tcp) : "";
    public string UdpError => _current != null && UdpActive ? ErrorFor(Udp) : "";
    public bool BadTcp => TcpError.Length != 0;
    public bool BadUdp => UdpError.Length != 0;
    public bool Loaded => _ip == "loaded";
    public bool None => _ip == "none";
    public bool Any => _ip == "any";
    public bool HasList => _current?.HasList == true;
    public bool V2 => _current?.Version == "2.0.0";
    public bool WsOff => _youtube == "disabled";
    public bool WsFake => _youtube == "ws-fake";
    public bool WsFirst => _youtube == "ws-disorder";
    public bool WsSecond => _youtube == "ws-disorder2";
    private FilterValues Draft => new(_game, _tcp, _udp, _ip, _updates, _youtube);
    private bool Free => _owner.CanEdit && _owner.EngineFree && _owner.Connected;
    public bool Editable => Free && _current != null && !Confirming;
    public bool Confirming => _pending != "";
    public bool CanApply => Editable && !BadTcp && !BadUdp && _current != null && _current.Prepare(Draft) != _current.Values;
    public bool CanUndo => Editable && _previous != null;
    public string IpHint => Any ? "Any · все IP-адреса. Фильтр может затронуть другие приложения."
        : None ? "None · список IP отключён. Правила по доменам остаются отдельными."
        : "Loaded · использовать IP-адреса из списка сборки.";
    public string Notice => !Free ? "Изменение доступно после остановки ядра и завершения проверки процессов."
        : _current == null ? _notice : CanApply && _notice.Length == 0 ? "Есть несохранённые изменения." : _notice;
    public string Confirmation => _pending == "undo" ? "Вернуть предыдущие настройки файлов этой сборки?"
        : $"Записать настройки в {_owner.Folder}? Изменения вступят в силу при следующем запуске ядра.";
    public string Changes
    {
        get
        {
            if (!Confirming || _current == null || (_pending != "undo" && (BadTcp || BadUdp))) return "";
            var before = _current.Values;
            var after = _pending == "undo" ? _previous?.Values : _current.Prepare(Draft);
            if (after == null) return "";
            var lines = new List<string>();
            void Add(string label, string a, string b)
            {
                if (a != b) lines.Add($"{label}   {a} → {b}");
            }
            static string Mode(string x) => x switch
            {
                "disabled" => "Выкл.", "all" => "TCP + UDP", "tcp" => "TCP", "udp" => "UDP",
                "loaded" => "Список", "none" => "Отключён", "any" => "Все IP", _ => x
            };
            Add("Game Filter", Mode(before.Game), Mode(after.Game));
            Add("Порты TCP", before.Tcp, after.Tcp);
            Add("Порты UDP", before.Udp, after.Udp);
            Add("IPSet", Mode(before.Ip), Mode(after.Ip));
            Add("YouTube WS", Mode(before.Youtube), Mode(after.Youtube));
            Add("Проверка обновлений", before.Updates ? "Вкл." : "Выкл.", after.Updates ? "Вкл." : "Выкл.");
            return string.Join(Environment.NewLine, lines);
        }
    }
    public ICommand SelectGame { get; }
    public ICommand SelectIp { get; }
    public ICommand SelectWs { get; }
    public ICommand Reload { get; }
    public ICommand Ask { get; }
    public ICommand Undo { get; }
    public ICommand Confirm { get; }
    public ICommand Cancel { get; }

    internal ServiceOptionsViewModel(InstallationViewModel owner)
    {
        _owner = owner;
        SelectGame = ReactiveCommand.Create<string>(x => { if (Editable) { _game = x; Changed(); } });
        SelectIp = ReactiveCommand.Create<string>(x => { if (Editable) { _ip = x; Changed(); } });
        SelectWs = ReactiveCommand.Create<string>(x => { if (Editable && V2) { _youtube = x; Changed(); } });
        Reload = ReactiveCommand.Create(Read);
        Ask = ReactiveCommand.Create(() => { if (CanApply) { _pending = "save"; Update(); } });
        Undo = ReactiveCommand.Create(() => { if (CanUndo) { _pending = "undo"; Update(); } });
        Cancel = ReactiveCommand.Create(() => { _pending = ""; Update(); });
        Confirm = ReactiveCommand.Create(Write);
        owner.Updated += Read;
        owner.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(owner.CanEdit) or nameof(owner.ObservationOnly) or nameof(owner.Connected))
            {
                if (!Free) _pending = "";
                Update();
            }
            if (e.PropertyName == nameof(owner.IsActive))
            {
                _pending = "";
                if (owner.IsActive && (_current == null || Draft == _current.Values)) Read();
                else Update();
            }
        };
    }

    private void Changed()
    {
        _notice = "";
        Update();
    }

    private void Read()
    {
        _pending = "";
        _notice = "";
        var old = _current;
        _current = null;
        try
        {
            if (_owner.Catalog is { } build)
            {
                _current = new ServiceOptions(build.Root, build.Version);
                if (old == null || !old.Matches(_current)) _previous = null;
                LoadValues();
            }
            else _previous = null;
        }
        catch (Exception e) { _notice = e.Message; }
        Update();
    }

    private void LoadValues()
    {
        if (_current == null) return;
        var v = _current.Values;
        (_game, _tcp, _udp, _ip, _updates, _youtube) = (v.Game, v.Tcp, v.Udp, v.Ip, v.Updates, v.Youtube);
        this.RaisePropertyChanged(nameof(Tcp));
        this.RaisePropertyChanged(nameof(Udp));
        this.RaisePropertyChanged(nameof(Updates));
    }

    private void Write()
    {
        if (!Confirming || !Free || _current == null || _owner.Catalog is not { } build) return;
        var undo = _pending == "undo";
        _pending = "";
        try
        {
            if (build.Root != _current.Root || build.Version != _current.Version ||
                !EngineMonitor.Read(build).Free)
                throw new InvalidOperationException("Сборка изменилась или ядро занято. Повторите проверку.");
            var old = _current;
            if (undo && _previous == null) return;
            _current = undo ? old.Restore(_previous!) : old.Save(Draft);
            _previous = undo ? null : old;
            LoadValues();
            _notice = undo ? "Предыдущие значения восстановлены." : "Сохранено. Настройки применятся при следующем запуске.";
            _owner.Log(undo ? "filtersUndo" : "filtersSaved");
        }
        catch (Exception e)
        {
            _notice = e.Message;
            _owner.Log("filtersError");
        }
        finally { Update(); }
    }

    private void Update()
    {
        foreach (var n in new[] { nameof(GameOff), nameof(GameAll), nameof(GameTcp), nameof(GameUdp), nameof(Loaded),
            nameof(None), nameof(Any), nameof(HasList), nameof(V2), nameof(WsOff), nameof(WsFake), nameof(WsFirst),
            nameof(WsSecond), nameof(Editable), nameof(Confirming), nameof(CanApply), nameof(CanUndo),
            nameof(TcpActive), nameof(UdpActive), nameof(GameHint), nameof(Changes),
            nameof(TcpError), nameof(UdpError), nameof(BadTcp), nameof(BadUdp), nameof(IpHint), nameof(Notice), nameof(Confirmation) }) this.RaisePropertyChanged(n);
    }
}
