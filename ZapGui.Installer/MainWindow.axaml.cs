using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using System.Diagnostics;
using ZapGui.Desktop.Services;

namespace ZapGui.Installer;

public partial class MainWindow : Window
{
    enum Page { Options, Core, Remove, Rollback, Progress, Done }
    Page page;
    readonly string version=typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
    Deployment target=new(WinIntegration.Default);
    string? current,previous,folder;
    bool download;
    CancellationTokenSource? operation;

    public MainWindow()
    {
        InitializeComponent();
        VersionLabel.Text=$"ZAPGUI    /    {version}     ·     WINDOWS  x64";
        AboutCore.Text=$"По запросу мастер загрузит Zapret {ReleaseFeed.Pinned} из {ReleaseFeed.Source} и проверит SHA-256. Сценарии не запускаются.";
        Closing+=(_,e)=>{if(page==Page.Progress){e.Cancel=true;operation?.Cancel();}};
        try
        {
            if(OperatingSystem.IsWindows())
            {
                target=new(WinIntegration.Existing()??WinIntegration.Default);
                Startup.IsChecked=AutomationSettings.Load().StartWindows;
                if(File.Exists(Path.Combine(target.Active,Deployment.Marker)))
                {
                    current=Deployment.Read(target.Active).Version;
                    var integration=new WinIntegration(target);
                    Desk.IsChecked=integration.Own(true);
                    MenuLink.IsChecked=integration.Own(false);
                    if(Directory.Exists(target.Previous))previous=Deployment.Read(target.Previous).Version;
                }
            }
            ShowPage(Program.Uninstall && current!=null?Page.Remove:Page.Options);
        }
        catch(Exception ex){ShowPage(Page.Options);Warn(ex.Message);}
    }
    void Warn(string text)
    {
        Error.Text=text;
        ToolTip.SetTip(Error,text);
    }
    void ShowPage(Page p)
    {
        page=p;
        Warn("");
        bool installed=current!=null;
        bool start=p==Page.Options;
        bool finished=p==Page.Done;
        bool busy=p==Page.Progress;
        Options.IsVisible=start;
        Core.IsVisible=p==Page.Core;
        Message.IsVisible=!start && !Core.IsVisible;
        Meter.IsVisible=busy;
        OpenFolder.IsVisible=OpenApp.IsVisible=finished && File.Exists(target.Exe);
        Delete.IsVisible=start && installed;
        Undo.IsVisible=start && previous!=null;
        Browse.IsVisible=!installed;
        ExitButton.IsVisible=Back.IsVisible=!finished&&!busy;
        Back.Content=start?"Отмена":"Назад";
        Next.Content=p switch
        {
            Page.Options=>"Далее  →",Page.Remove=>"Удалить",Page.Rollback=>"Вернуть версию",
            Page.Progress=>"Отмена",Page.Done=>"Готово",_=>installed?(current==version?"Восстановить":"Обновить"):"Установить"
        };
        Next.IsEnabled=true;
        Location.Text=target.Root;
        ToolTip.SetTip(Location,target.Root);
        if(installed)
        {
            Heading.Text=current==version?"Управление ZapGui":"Обновление ZapGui";
            Intro.Text=$"Установлена версия {current}. "+(current==version?"Можно восстановить приложение или изменить параметры.":$"Мастер заменит её на {version}. Профиль и статистика сохранятся.");
        }
        if(p==Page.Remove || p==Page.Rollback)
        {
            TitleText.Text=p==Page.Remove?"Удалить ZapGui?":$"Вернуть ZapGui {previous}?";
            Detail.Text=p==Page.Remove?"Будут удалены файлы программы, её ярлыки и резервная версия. Настройки, статистика и сборки Zapret останутся на компьютере.":"Мастер поменяет местами текущую и резервную версии. База данных и настройки останутся в текущем состоянии.";
        }
        string[] labels=["Приложение","Сборка Zapret",p==Page.Remove?"Удаление":p==Page.Rollback?"Откат":"Установка","Завершение"];
        TextBlock[] steps=[Step1,Step2,Step3,Step4];
        int active=start?0:p==Page.Core?1:finished?3:2;
        for(int i=0;i<4;i++)
        {
            steps[i].Text=$"0{i+1}     {labels[i]}";
            steps[i].Foreground=Brush.Parse(i==active?"#E2C5FF":"#A89CBE");
            steps[i].FontWeight=i==active?FontWeight.Bold:FontWeight.Normal;
        }
    }
    void OpenInstalledFolder(object? sender,RoutedEventArgs e)
    {
        try
        {
            if(!Directory.Exists(target.Active))throw new DirectoryNotFoundException(target.Active);
            using var process=Process.Start(new ProcessStartInfo(target.Active){UseShellExecute=true,Verb="open"});
            Warn("");
        }
        catch(Exception ex){Warn("Не удалось открыть папку. "+ex.Message);}
    }
    void Drag(object? s,PointerPressedEventArgs e){if(e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)BeginMoveDrag(e);}
    void Exit(object? s,RoutedEventArgs e)=>Close();
    void GoBack(object? s,RoutedEventArgs e){if(page==Page.Options)Close();else ShowPage(Page.Options);}
    void AskRemove(object? s,RoutedEventArgs e)=>ShowPage(Page.Remove);
    void AskRollback(object? s,RoutedEventArgs e)=>ShowPage(Page.Rollback);
    async Task<string?> Pick(string title)
    {
        var items=await StorageProvider.OpenFolderPickerAsync(new(){Title=title,AllowMultiple=false});
        return items.FirstOrDefault()?.TryGetLocalPath();
    }
    async void PickApp(object? s,RoutedEventArgs e)
    {
        try
        {
            if(await Pick("Куда установить ZapGui?") is not {} path)return;
            var candidate=new Deployment(Path.GetFileName(path).Equals("ZapGui",StringComparison.OrdinalIgnoreCase)?path:Path.Combine(path,"ZapGui"));
            if(Directory.Exists(candidate.Active))throw new IOException("Выберите новую папку.");
            candidate.Validate();
            target=candidate;
            ShowPage(Page.Options);
        }
        catch(Exception ex){Warn(ex.Message);}
    }
    async void PickCore(object? s,RoutedEventArgs e)
    {
        try
        {
            if(await Pick("Папка Zapret с service.bat") is not {} path)return;
            var catalog=BuildCatalog.Inspect(path);
            folder=path;download=false;
            CoreInfo.Text=$"Zapret {catalog.Version}  ·  {path}";
            Warn("");
        }
        catch(Exception ex){Warn(ex.Message);}
    }
    void DownloadCore(object? s,RoutedEventArgs e){download=true;folder=null;CoreInfo.Text=$"Загрузить Zapret {ReleaseFeed.Pinned} при установке";Warn("");}
    void SkipCore(object? s,RoutedEventArgs e){download=false;folder=null;CoreInfo.Text="Оставить текущие настройки";Warn("");}
    void Report(int n,string label)
    {
        TaskLabel.Text=label;
        Percent.Text=n+"%";
        Fill.Width=462*n/100d;
    }
    async void Continue(object? sender,RoutedEventArgs e)
    {
        if(page==Page.Progress){operation?.Cancel();Next.IsEnabled=false;return;}
        if(page==Page.Done)
        {
            try
            {
                if(OpenApp.IsVisible && OpenApp.IsChecked==true)
                    Process.Start(new ProcessStartInfo(target.Exe){WorkingDirectory=target.Active,UseShellExecute=false});
                Close();
            }
            catch(Exception ex){OpenApp.IsChecked=false;Warn(ex.Message);}
            return;
        }
        var from=page;
        var windows=new WinIntegration(target);
        string? staged=null,extra=null;
        using var cts=new CancellationTokenSource();
        var token=cts.Token;
        try
        {
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
            windows.Validate();
            if(from==Page.Options)
            {
                if(current!=null && Version.Parse(current)>Version.Parse(version))throw new IOException("Установлена более новая версия. Для отката используйте резервную копию.");
                ShowPage(Page.Core);return;
            }
            operation=cts;
            ShowPage(Page.Progress);
            bool install=from==Page.Core;
            bool remove=from==Page.Remove;
            TitleText.Text=install?"Устанавливаем ZapGui":remove?"Удаляем ZapGui":"Возвращаем версию";
            Detail.Text=target.Root;
            Report(0,"Проверка файлов");
            BuildCatalog? catalog=null;
            if(install)
            {
                if(download)
                {
                    Report(3,"Загрузка Zapret с GitHub");
                    var v=ReleaseFeed.Pinned;
                    var bytes=await ReleaseFeed.Download($"https://github.com/{ReleaseFeed.Source}/releases/download/{v}/zapret-discord-youtube-{v}.zip",token);
                    extra=Path.Combine(WinIntegration.Local,"ZapGui","builds",v+"-"+Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(extra);
                    await Task.Run(()=>ReleaseFeed.Extract(bytes,extra,token));
                }
                if(folder!=null || extra!=null)
                {
                    Report(8,"Проверка сборки Zapret");
                    catalog=await Task.Run(()=>{
                        var path=folder??Path.GetDirectoryName(Directory.EnumerateFiles(extra!,"service.bat",SearchOption.AllDirectories).Single())!;
                        var c=BuildCatalog.Inspect(path);
                        if(download && c.Version!=ReleaseFeed.Pinned)throw new InvalidDataException("Версия Zapret не совпадает.");
                        foreach(var name in c.Names){token.ThrowIfCancellationRequested();BuildFiles.Verify(c,name);}
                        return c;
                    });
                }
                Report(12,"Проверка пакета ZapGui");
                IProgress<int> progress=new Progress<int>(n=>{if(operation!=null)Report(12+n*82/100,"Распаковка приложения");});
                staged=await Task.Run(()=>{
                    var asm=typeof(MainWindow).Assembly;
                    if(!string.IsNullOrEmpty(asm.Location))
                        throw new IOException("Для установки используйте опубликованный единый EXE.");
                    using var zip=asm.GetManifestResourceStream("ZapGui.Payload")??throw new IOException("Нет встроенного пакета.");
                    using var hash=new StreamReader(asm.GetManifestResourceStream("ZapGui.Hash")!);
                    return target.Prepare(zip,version,hash.ReadToEnd(),Environment.ProcessPath!,progress.Report,token);
                });
            }
            token.ThrowIfCancellationRequested();
            Next.IsVisible=false;
            operation=null;
            Report(96,"Применение изменений");
            WinIntegration.CheckClosed();
            if(remove)target.Remove(()=>windows.Apply(null,false,false,false,null));
            else target.Activate(staged??target.Previous,v=>windows.Apply(v,Desk.IsChecked==true,MenuLink.IsChecked==true,Startup.IsChecked==true,catalog));
            extra=null;
            ShowPage(Page.Done);
            TitleText.Text=remove?"ZapGui удалён":install?"ZapGui готов к работе":"Версия восстановлена";
            Detail.Text=remove?"Личные данные и папка Zapret сохранены.":$"ZapGui { (install?version:previous) } установлен для вашей учётной записи Windows. Параметры можно изменить в настройках приложения.";
        }
        catch(Exception ex)
        {
            ShowPage(from);
            Warn(ex is OperationCanceledException?"Операция отменена или истекло время ожидания.":ex.Message);
        }
        finally
        {
            operation=null;
            Next.IsVisible=true;
            foreach(var path in new[]{staged,extra})
                if(path!=null && Directory.Exists(path))try{Directory.Delete(path,true);}catch{}
        }
    }
}
