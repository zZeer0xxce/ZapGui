using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ZapGui.Desktop.Views;

public partial class LogsView
{
    private void SelectFeed(object? sender, RoutedEventArgs args)
    {
        bool console = sender == ConsoleButton;
        JournalBody.IsVisible = !console;
        ConsoleBody.IsVisible = console;
        JournalButton.Classes.Set("active", !console);
        ConsoleButton.Classes.Set("active", console);
    }
}
