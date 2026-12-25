using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class InstallationView
{
    private void SettingsLoaded(object? sender, RoutedEventArgs e)
    {
        if(DataContext is InstallationViewModel { JumpToUpdates:true } vm){vm.JumpToUpdates=false;ShowSettingsPage(ReleaseTab);return;}
        ShowSettingsPage(DataContext is InstallationViewModel { Connected: true, ObservationOnly: true }
            ? DiagnosticTab : GeneralTab);
    }

    private void OpenNews(object? sender,RoutedEventArgs e)
    {
        if(TopLevel.GetTopLevel(this) is MainWindow window)window.ShowNews();
    }

    internal void UpdatesPage()=>ShowSettingsPage(ReleaseTab);

    private void SelectSettingsTab(object? sender, RoutedEventArgs e)
    {
        if (sender is Button tab) ShowSettingsPage(tab);
    }

    private void ShowSettingsPage(Button tab)
    {
        bool filters = tab == FilterTab;
        bool releases = tab == ReleaseTab;
        bool diagnostics = tab == DiagnosticTab;
        StylePage.IsVisible = tab == StyleTab;
        StyleTab.Classes.Set("active", StylePage.IsVisible);
        AutomationPage.IsVisible = tab == AutomationTab;
        bool general = tab != AutomationTab && tab != StyleTab && !filters && !releases && !diagnostics;
        GeneralPage.IsVisible = general;
        FilterPage.IsVisible = filters;
        ReleasePage.IsVisible = releases;
        DiagnosticPage.IsVisible = diagnostics;
        OperationPage.IsVisible = releases || diagnostics;
        InventoryPage.IsVisible = diagnostics;
        GeneralTab.Classes.Set("active", general);
        FilterTab.Classes.Set("active", filters);
        ReleaseTab.Classes.Set("active", releases);
        DiagnosticTab.Classes.Set("active", diagnostics);
        SettingsScroll.Offset = new Vector(0, 0);
    }
}
