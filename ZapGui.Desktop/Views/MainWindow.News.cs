using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ZapGui.Desktop.Services;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class MainWindow
{
    private static string NewsMarker=>Path.Combine(Path.GetDirectoryName(GuideMarker)!,"last-version.txt");
    private bool NewsPending(MainWindowViewModel vm)
    {
        try
        {
            if(File.Exists(NewsMarker) && Version.TryParse(File.ReadAllText(NewsMarker).Trim(),out var old))
                return Version.Parse(DesktopUpdate.Current)>old;
            if(File.Exists(GuideMarker) || vm.HadProfile)return true;
            if(vm.Settings is not InstallationViewModel {ManagedInstall:true})MarkNews();
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        return false;
    }
    private void MarkNews()
    {
        var path=NewsMarker;
        var temp=path+"."+Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if(File.Exists(path) && Version.TryParse(File.ReadAllText(path),out var version)
                && version>=Version.Parse(DesktopUpdate.Current))return;
            File.WriteAllText(temp,DesktopUpdate.Current);
            File.Move(temp,path,true);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            if(DataContext is MainWindowViewModel {Home:HomeViewModel home})
                home.Toast.Show("Что нового","Не удалось сохранить отметку о просмотре.",warning:true);
        }
        finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    internal void ShowNews()
    {
        if(TourOverlay.IsVisible || DataContext is not MainWindowViewModel {Home:HomeViewModel {IsBusy:false}})return;
        Expand();
        NewsTitle.Text="Что нового в ZapGui "+DesktopUpdate.Current;
        NewsOverlay.IsVisible=true;
        NewsClose.Focus();
    }
    private void DismissNews()
    {
        NewsOverlay.IsVisible=false;
        MarkNews();
    }
    private void NewsAction(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not MainWindowViewModel vm)return;
        DismissNews();
        if(sender==NewsProfile)
        {
            vm.Achievements.Open.Execute(null);
            if(!vm.Achievements.Editing && vm.Achievements.Ready)vm.Achievements.Edit.Execute(null);
        }
        if(sender==NewsUpdates && vm.Settings is InstallationViewModel settings)
        {
            if(vm.Current==settings && this.GetVisualDescendants().OfType<InstallationView>().FirstOrDefault() is {} view)
                view.UpdatesPage();
            else
            {
                settings.JumpToUpdates=true;
                settings.Open.Execute(null);
            }
        }
    }
}
