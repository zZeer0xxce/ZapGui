using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class InstallationView : UserControl
{
    public InstallationView() => InitializeComponent();

    private void ShowApplicationFolder(object? sender,RoutedEventArgs e)
    {
        try
        {
            using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                AppContext.BaseDirectory){UseShellExecute=true,Verb="open"});
        }
        catch(Exception ex)
        {
            if(DataContext is InstallationViewModel vm)vm.Report("Не удалось открыть папку. "+ex.Message);
        }
    }

    private void ReplayGuide(object? sender,RoutedEventArgs e)
    {
        if(TopLevel.GetTopLevel(this) is MainWindow window)window.BeginGuide();
    }

    private async void PickFolder(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not InstallationViewModel vm || !vm.CanEdit) return;
        try
        {
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage == null || !storage.CanPickFolder)
            {
                vm.Report("Системное окно выбора папки недоступно.");
                return;
            }
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Выберите папку с service.bat",
                AllowMultiple = false
            });
            if (folders.Count == 0) return;
            using var folder = folders[0];
            var path = folder.TryGetLocalPath();
            if (path == null)
                vm.Report("Нужна локальная папка.");
            else
                await vm.LoadAsync(path);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            vm.Report("Не удалось выбрать папку. " + ex.Message);
        }
    }
}
