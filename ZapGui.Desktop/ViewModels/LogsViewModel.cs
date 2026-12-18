using System;
using System.Linq;
using System.Windows.Input;
using Avalonia.Media;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed class LogLine
{
    public string Time { get; }
    public string Date { get; }
    public string Level { get; }
    public string Source { get; }
    public string Message { get; }
    public string Text => $"{Date} {Time}  [{Level}]  {Source}  ·  {Message}";
    private static readonly IBrush Green = new SolidColorBrush(Color.Parse("#4ADE80"));
    private static readonly IBrush Yellow = new SolidColorBrush(Color.Parse("#FBBF24"));
    private static readonly IBrush Red = new SolidColorBrush(Color.Parse("#F87171"));
    private static readonly IBrush Purple = new SolidColorBrush(Color.Parse("#C084FC"));
    private static readonly IBrush Gray = new SolidColorBrush(Color.Parse("#AAAAB5"));
    public IBrush Tint { get; }
    internal LogLine(EventJournal.Stamp entry)
    {
        var local = entry.At.ToLocalTime();
        Time = local.ToString("HH:mm:ss");
        Date = local.ToString("dd.MM.yyyy");
        var data = EventJournal.Events[entry.Code];
        Level = data.Level;
        Source = data.Source;
        Message = data.Text;
        Tint = Level switch
        {
            "SUCCESS" => Green,
            "WARNING" => Yellow,
            "ERROR" => Red,
            "DEBUG" => Purple,
            _ => Gray
        };
    }
}

public sealed class LogsViewModel : SectionViewModel
{
    private readonly EventJournal _journal = new();
    private LogLine[] _lines = [];
    private string _query = "";
    private string _level = "Все";
    private string _feedback = "";
    private bool _confirming;
    private bool _diskProblem;
    public LogLine[] Rows { get; private set; } = [];
    public string Count => $"{Rows.Length} из {_journal.Entries.Count}";
    public bool Empty => Rows.Length == 0;
    public bool NotEmpty => !Empty;
    public bool NoQuery => Query.Length == 0;
    public bool Follow { get; set; } = true;
    public string EmptyText => _journal.Entries.Count == 0 ? "Журнал пуст" : "Нет подходящих событий";
    public string Footer => _diskProblem ? "Журнал недоступен на диске. Новые события видны в этом окне."
        : _feedback.Length > 0 ? _feedback : "Последние 500 событий   ·   Новые сверху   ·   TXT учитывает фильтры";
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
    public bool Confirming
    {
        get => _confirming;
        private set => this.RaiseAndSetIfChanged(ref _confirming, value);
    }
    public bool All => _level == "Все";
    public bool Info => _level == "INFO";
    public bool Success => _level == "SUCCESS";
    public bool Warning => _level == "WARNING";
    public bool Error => _level == "ERROR";
    public bool Debug => _level == "DEBUG";
    public ICommand Filter { get; }
    public ICommand Ask { get; }
    public ICommand Cancel { get; }
    public ICommand Clear { get; }

    internal LogsViewModel(Action<SectionViewModel> navigate) : base("Логи", "Журнал событий", navigate)
    {
        Filter = ReactiveCommand.Create<string>(level =>
        {
            _level = level;
            foreach (var property in new[] { nameof(All), nameof(Info), nameof(Success), nameof(Warning), nameof(Error), nameof(Debug) })
                this.RaisePropertyChanged(property);
            Apply();
        });
        Ask = ReactiveCommand.Create(() => { Confirming = true; });
        Cancel = ReactiveCommand.Create(() => { Confirming = false; });
        Clear = ReactiveCommand.Create(() =>
        {
            if (!Confirming) return;
            Confirming = false;
            if (!_journal.Clear()) { Report("Не удалось удалить журнал."); return; }
            _diskProblem = false;
            _lines = [];
            Apply();
            Report("Журнал очищен.");
        });
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsActive) && !IsActive) Confirming = false;
        };
        if (Avalonia.Controls.Design.IsDesignMode) return;
        _journal.Load();
        Add("open");
    }

    internal void Add(string code)
    {
        if (Avalonia.Controls.Design.IsDesignMode || !EventJournal.Events.ContainsKey(code)) return;
        _diskProblem = !_journal.Add(code);
        _lines = _journal.Entries.Select(s => new LogLine(s)).ToArray();
        Report("");
        Apply();
    }

    internal void Report(string message)
    {
        _feedback = message;
        this.RaisePropertyChanged(nameof(Footer));
    }

    private void Apply()
    {
        var query = Query.Trim();
        Rows = _lines
            .Where(r => (All || r.Level == _level) && r.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        this.RaisePropertyChanged(nameof(Rows));
        this.RaisePropertyChanged(nameof(Count));
        this.RaisePropertyChanged(nameof(Empty));
        this.RaisePropertyChanged(nameof(NotEmpty));
        this.RaisePropertyChanged(nameof(EmptyText));
    }
}
