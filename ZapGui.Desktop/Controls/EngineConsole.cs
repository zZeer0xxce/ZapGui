using System;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.Controls;

public sealed class EngineConsole : Grid
{
    private readonly ConsoleSearch _search = new();
    private readonly TextBlock _hint = new() { Foreground = Brushes.Silver, FontSize = 12 };
    private readonly CheckBox _follow = new() { Content = "Автопрокрутка", IsChecked = true };
    private readonly StackPanel _lines = new() { Spacing = 3 };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private int _revision = -1;
    private string[] _shown = Array.Empty<string>();
    private static readonly FontFamily Mono = new("Consolas");
    private static readonly IBrush Error = new SolidColorBrush(Color.Parse("#FF8995"));
    private static readonly IBrush Warning = new SolidColorBrush(Color.Parse("#FFC569"));

    public EngineConsole()
    {
        RowDefinitions = new RowDefinitions("Auto,*,Auto");
        var tools = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), Margin = new Thickness(0,0,0,12) };
        void Add(Control control, int index)
        {
            control.Margin = new Thickness(0,0,8,0);
            SetColumn(control, index);
            tools.Children.Add(control);
        }
        void ActionButton(string text, int col, Action click)
        {
            var button = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center };
            button.Classes.Add("secondary");
            button.Click += (_, _) => click();
            Add(button, col);
        }
        Add(_search, 0);
        ActionButton("Копировать", 1, Copy);
        ActionButton("Экспорт TXT", 2, Export);
        ActionButton("Очистить", 3, () => { SessionOutput.Clear(); Refresh(); });
        Children.Add(tools);
        _scroll.Content = _lines;
        var panel = new Border { Background = new SolidColorBrush(Color.Parse("#111116")),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(14), Child = _scroll };
        SetRow(panel, 1);
        Children.Add(panel);
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0,10,0,0) };
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.TextWrapping = TextWrapping.Wrap;
        footer.Children.Add(_hint);
        _follow.Classes.Add("voidCheck");
        _follow.FontSize = 12;
        _follow.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(_follow,1);
        footer.Children.Add(_follow);
        SetRow(footer,2);
        Children.Add(footer);
        _search.Field.TextChanged += (_, _) => { _revision = -1; Refresh(); };
        _follow.Click += (_, _) => { if (_follow.IsChecked == true) _scroll.ScrollToEnd(); };
        _timer.Tick += (_, _) => Refresh();
        AttachedToVisualTree += (_, _) => { _timer.Start(); Refresh(); };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    private void Refresh()
    {
        if (!IsVisible || _revision == SessionOutput.Revision) return;
        _revision = SessionOutput.Revision;
        var query = _search.Field.Text?.Trim() ?? "";
        var rows = SessionOutput.Snapshot().Where(s => s.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (rows.Length < _shown.Length || !rows.Take(_shown.Length).SequenceEqual(_shown))
        {
            _lines.Children.Clear();
            _shown = Array.Empty<string>();
        }
        foreach (var row in rows.Skip(_shown.Length))
        {
            var lower = row.ToLowerInvariant();
            var brush = lower.Contains("[stderr]") || lower.Contains("error") || lower.Contains("ошиб") ? Error :
                lower.Contains("warn") || lower.Contains("предупреж") ? Warning : Brushes.Gainsboro;
            _lines.Children.Add(new TextBlock { Text = row, Foreground = brush, FontFamily = Mono,
                FontSize = 13, TextWrapping = TextWrapping.Wrap });
        }
        _shown = rows;
        _hint.Text = rows.Length == 0 ? (query.Length == 0 ? "Здесь появится вывод запущенной через ZapGui сессии." : "Совпадений нет.")
            : $"Строк · {rows.Length}   /   В памяти хранятся последние 600 строк";
        if (_follow.IsChecked == true) Dispatcher.UIThread.Post(() => _scroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    private async void Copy()
    {
        if (_shown.Length == 0) return;
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard ?? throw new InvalidOperationException();
            await clipboard.SetTextAsync(string.Join(Environment.NewLine, _shown));
            _hint.Text = "Скопировано";
        }
        catch (Exception) { _hint.Text = "Не удалось скопировать вывод."; }
    }

    private async void Export()
    {
        var rows = _shown;
        if (rows.Length == 0) return;
        try
        {
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider ?? throw new InvalidOperationException();
            using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                { Title = "Сохранить вывод Zapret", SuggestedFileName = $"Zapret-{DateTime.Now:yyyyMMdd-HHmmss}.txt", DefaultExtension = "txt" });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
            foreach (var line in rows) await writer.WriteLineAsync(line);
            _hint.Text = "Вывод сохранён";
        }
        catch (Exception) { _hint.Text = "Не удалось сохранить вывод."; }
    }
}

public partial class ConsoleSearch : UserControl
{
    internal TextBox Field => Input;

    public ConsoleSearch()
    {
        InitializeComponent();
        Input.TextChanged += (_, _) => Suggestion.IsVisible = string.IsNullOrEmpty(Input.Text);
    }
}
