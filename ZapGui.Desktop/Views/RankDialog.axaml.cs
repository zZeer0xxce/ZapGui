using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class AchievementsView
{
    private bool _ranksOpen;

    private async void ShowRanks(object? sender, RoutedEventArgs e)
    {
        if (_ranksOpen || DataContext is not AchievementsViewModel profile ||
            TopLevel.GetTopLevel(this) is not Window parent) return;
        _ranksOpen = true;
        try
        {
            var dialog = new RankDialog { DataContext = profile.GetRankOverview() };
            void Refresh(object? source, PropertyChangedEventArgs args)
            {
                if (args.PropertyName is null or "" or nameof(AchievementsViewModel.Lifetime))
                    dialog.DataContext = profile.GetRankOverview();
            }
            profile.PropertyChanged += Refresh;
            try { await dialog.ShowDialog(parent); }
            finally { profile.PropertyChanged -= Refresh; }
        }
        finally { _ranksOpen = false; }
    }
}

public partial class RankDialog : Window
{
    public RankDialog()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        };
    }

    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
}
