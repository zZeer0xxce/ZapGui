using System;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class LogsView : UserControl
{
    public LogsView()
    {
        InitializeComponent();
        Feed.PropertyChanged += (_, e) =>
        {
            if (e.Property == ItemsControl.ItemsSourceProperty && DataContext is LogsViewModel { Follow: true })
                LogScroll.Offset = new Vector(0, 0);
        };
    }

    private async void CopyLine(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LogLine row } || DataContext is not LogsViewModel vm) return;
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard == null) { vm.Report("Буфер обмена недоступен."); return; }
            await clipboard.SetTextAsync(row.Text);
            vm.Report("Строка скопирована.");
        }
        catch (Exception) { vm.Report("Не удалось скопировать строку."); }
    }

    private async void ExportText(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LogsViewModel vm || vm.Empty) return;
        var lines = vm.Rows.Select(row => row.Text).ToArray();
        try
        {
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage == null || !storage.CanSave) { vm.Report("Сохранение недоступно."); return; }
            using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Экспорт журнала",
                SuggestedFileName = $"ZapGui-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
                DefaultExtension = "txt",
                FileTypeChoices = new[] { new FilePickerFileType("Текстовый файл") { Patterns = new[] { "*.txt" } } }
            });
            if (file == null) return;
            await using (var stream = await file.OpenWriteAsync())
            {
                if (stream.CanSeek) stream.SetLength(0);
                await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
                foreach (var line in lines) await writer.WriteLineAsync(line);
            }
            vm.Report($"Сохранено строк: {lines.Length}");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { vm.Report("Не удалось сохранить TXT. Проверьте доступ к папке."); }
    }
}
