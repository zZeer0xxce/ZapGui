using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class InstallationViewModel
{
    private const string AppRepository = "zZeer0xxce/ZapGui";
    private sealed record Options(bool Flow, bool App,string Previous,long FlowTime=0,long AppTime=0,
        string? FlowVersion=null,string? AppVersion=null,string? FlowNotice=null,string? AppNotice=null);
    private static readonly string DataFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZapGui");
    private static readonly string OptionsFile=Path.Combine(DataFolder,"updates.json");
    private Options _prefs=new(false,false,"");
    private ReleaseInfo? _flowRelease,_appRelease;
    private CancellationTokenSource? _operation;
    private string _flowText="Источник · github.com/Flowseal/zapret-discord-youtube",_appText="Источник · github.com/"+AppRepository,_result="";
    public bool AutoFlow { get=>_prefs.Flow; set=>Store(_prefs with { Flow=value }); }
    public bool AutoApp { get=>_prefs.App; set=>Store(_prefs with { App=value }); }
    public bool Updating=>_operation!=null;
    public bool HasBuildPage=>_flowRelease!=null;
    public string AppLinkLabel=>_appRelease==null?"Релизы ↗":"Выпуск ↗";
    public bool HasZip=>_flowRelease?.Download!=null && NewFlow;
    public bool CanSwitchBuild=>!Updating && CanEdit && (!Connected || EngineFree);
    public bool HasRollback=>!string.IsNullOrEmpty(_prefs.Previous) && !string.Equals(Folder,_prefs.Previous,StringComparison.OrdinalIgnoreCase);
    public string PreviousFolder=>_prefs.Previous;
    public string FlowText=>_flowText;
    public string AppText=>_appText;
    public string UpdateResult=>_result;
    public bool HasResult=>_result.Length!=0;
    public ICommand CheckFlow {get; private set;}=null!;
    public ICommand CheckGui {get; private set;}=null!;
    public ICommand OpenRelease {get; private set;}=null!;
    public ICommand FetchBuild {get; private set;}=null!;
    public ICommand UndoBuild {get; private set;}=null!;
    public ICommand CancelUpdate {get; private set;}=null!;
    public ICommand Diagnose {get; private set;}=null!;
    internal Func<bool>? CloseForSetup { get; set; }
    public bool NewDesktop => _appRelease is {} app && Version.TryParse(app.Version,out var release) && release>Version.Parse(DesktopUpdate.Current);
    public bool CanDownloadDesktop => NewDesktop && DesktopUpdate.Enabled;
    public string UpdateHint => DesktopUpdate.Enabled
        ? "После загрузки ZapGui проверит подпись и откроет мастер обновления. Сначала остановите сессию."
        : "Предварительная сборка без ключа выпуска. Скачайте установщик со страницы релизов.";
    private static string MaintenanceFile => Path.Combine(AppContext.BaseDirectory,"ZapGui-Setup.exe");
    public bool ManagedInstall => File.Exists(MaintenanceFile) && File.Exists(Path.Combine(AppContext.BaseDirectory,".zapgui-install.json"));
    public ICommand UpgradeApp {get; private set;}=null!;
    public ICommand Maintenance {get; private set;}=null!;
    private async Task Setup(bool update,CancellationToken token)
    {
        if(!CanEdit || CloseForSetup==null) throw new IOException("Остановите сессию, завершите тестирование и повторите.");
        string file;
        if(update)
        {
            if(!CanDownloadDesktop || _appRelease==null)return;
            _result="Проверяем подпись выпуска…";
            UpdateUi();
            file=await DesktopUpdate.Download(_appRelease.Version,Track("ZapGui"),token);
            EndTransfer();
        }
        else
        {
            if(!ManagedInstall)return;
            file=MaintenanceFile;
        }
        token.ThrowIfCancellationRequested();
        if(!CanEdit || CloseForSetup==null)throw new IOException("Завершите сессию и повторите.");
        using var proc=Process.Start(new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)!})
            ??throw new IOException("Не удалось открыть мастер.");
        _result=CloseForSetup()?"Открываем мастер…":"Выйдите из ZapGui через трей для продолжения.";
    }
    private void InitUpdates()
    {
        try
        {
            if (File.Exists(OptionsFile)) _prefs=JsonSerializer.Deserialize<Options>(File.ReadAllText(OptionsFile))??_prefs;
        }
        catch (Exception) { _result="Не удалось прочитать updates.json."; }
        UpgradeApp=ReactiveCommand.CreateFromTask(()=>RunUpdate(t=>Setup(true,t)));
        Maintenance=ReactiveCommand.CreateFromTask(()=>RunUpdate(t=>Setup(false,t)));
        CheckFlow=ReactiveCommand.CreateFromTask(()=>RunUpdate(t=>Check(true,t)));
        CheckGui=ReactiveCommand.CreateFromTask(()=>RunUpdate(t=>Check(false,t)));
        OpenRelease=ReactiveCommand.Create<string>(which=>
        {
            var url=which=="flow" ? _flowRelease?.Page : (_appRelease?.Page ?? $"https://github.com/{AppRepository}/releases");
            if (url==null) return;
            try { Process.Start(new ProcessStartInfo(url){UseShellExecute=true}); }
            catch(Exception) { _result=url; UpdateUi(); }
        });
        FetchBuild=ReactiveCommand.CreateFromTask(()=>RunUpdate(Install));
        UndoBuild=ReactiveCommand.CreateFromTask(()=>RunUpdate(t=>Switch(_prefs.Previous,t)));
        CancelUpdate=ReactiveCommand.Create(()=>_operation?.Cancel());
        Diagnose=ReactiveCommand.CreateFromTask(()=>RunUpdate(Diagnostics));
        Updated+=FirstScan;
        Updated+=UpdateUi;
    }

    private void FirstScan()
    {
        Updated-=FirstScan;
        if (!Avalonia.Controls.Design.IsDesignMode && (AutoApp || AutoFlow)) _=RunUpdate(Startup);
    }

    private bool Store(Options next)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            var temp=OptionsFile+Guid.NewGuid().ToString("N")+".tmp";
            try { File.WriteAllText(temp,JsonSerializer.Serialize(next)); File.Move(temp,OptionsFile,true); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            _prefs=next;
            return true;
        }
        catch (Exception e) { _result="Не удалось сохранить параметры. "+e.Message; return false; }
        finally { UpdateUi(); }
    }

    private void UpdateUi()
    {
        foreach (var n in new[]{nameof(AppChecked),nameof(FlowChecked),nameof(LatestApp),nameof(LatestFlow),
            nameof(LocalFlow),nameof(AppNotes),nameof(FlowNotes),nameof(ShowAppNotes),nameof(ShowFlowNotes),nameof(NewFlow),
            nameof(NewDesktop),nameof(CanDownloadDesktop),nameof(Updating),nameof(CanSwitchBuild),nameof(HasRollback),nameof(PreviousFolder),
            nameof(HasBuildPage),nameof(AppLinkLabel),nameof(HasZip),nameof(FlowText),nameof(AppText),
            nameof(UpdateResult),nameof(HasResult),nameof(AutoFlow),nameof(AutoApp)}) this.RaisePropertyChanged(n);
    }

    private async Task RunUpdate(Func<CancellationToken,Task> action)
    {
        if (Updating) return;
        using var cts=new CancellationTokenSource();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        _operation=cts;
        _result="Выполняется проверка…";
        UpdateUi();
        try { await action(deadline.Token); }
        catch(OperationCanceledException) when (cts.IsCancellationRequested) { _result="Операция отменена пользователем."; }
        catch(OperationCanceledException) when (deadline.IsCancellationRequested) { _result="Операция заняла больше 10 минут."; }
        catch(OperationCanceledException) { _result="Истекло время ожидания сетевого запроса."; }
        catch(Exception e) { _result="Операция не завершена. "+e.Message; }
        finally
        {
            EndTransfer();
            _operation=null;
            UpdateUi();
            if (_result.Length>0) Controls.Inbox.Record("ZapGui",_result);
        }
    }

    private async Task Startup(CancellationToken token)
    {
        if (AutoFlow)
        {
            try { await Check(true,token); }
            catch(Exception e) when (!token.IsCancellationRequested) { _flowText=e.Message; }
        }
        if (AutoApp) await Check(false,token);
        _result="";
    }

    private async Task Check(bool flow,CancellationToken token)
    {
        if (flow) _flowRelease=null; else _appRelease=null;
        var repo=flow?ReleaseFeed.Source:AppRepository;
        void ShowStep(string text)
        {
            if (flow) _flowText=text; else _appText=text;
            _result="";
            UpdateUi();
        }
        ReleaseInfo release;
        try { release=await ReleaseFeed.Latest(repo,token,ShowStep); }
        catch (OperationCanceledException)
        {
            ShowStep("Проверка остановлена.");
            throw;
        }
        catch (Exception e)
        {
            ShowStep("Не удалось проверить "+repo+". "+e.Message);
            return;
        }
        token.ThrowIfCancellationRequested();
        var current=flow?Catalog?.Version:DesktopUpdate.Current;
        var status=!Version.TryParse(current,out var local)?"Доступна сборка":Version.Parse(release.Version)>local?"Есть обновление":"Обновление не требуется";
        var info=status;
        if (flow)
        {
            _flowRelease=release;
            _flowText=info+(NewFlow && release.Download==null?" · Скачивание доступно на GitHub":"");
        }
        else
        {
            _appRelease=release;
            _appText=info;

        }
        _result="";
        Remember(flow,release);
    }

    private async Task Install(CancellationToken token)
    {
        if (!HasZip || _flowRelease?.Download is not { } url || !CanEdit || Connected && !EngineFree) return;
        var original=Catalog;
        _result="Загружаем ZIP и проверяем SHA-256…";
        UpdateUi();
        var bytes=await ReleaseFeed.Download(url,token,Track("Zapret"));
        EndTransfer();
        _result="Проверяем файлы и подключаем сборку…";
        UpdateUi();
        var dest=Path.Combine(DataFolder,"builds",ReleaseFeed.Pinned+"-"+Guid.NewGuid().ToString("N"));
        var keep=false;
        try
        {
            var path=await Task.Run(()=>
            {
                Directory.CreateDirectory(dest);
                ReleaseFeed.Extract(bytes,dest,token);
                var script=Directory.EnumerateFiles(dest,"service.bat",SearchOption.AllDirectories).Single();
                var folder=Path.GetDirectoryName(script)!;
                var catalog=BuildCatalog.Inspect(folder);
                if (catalog.Version!=ReleaseFeed.Pinned) throw new InvalidDataException("Версия архива отличается от заявленной.");
                VerifyAll(catalog,token);
                return folder;
            },token);
            if (!ReferenceEquals(Catalog,original)) throw new IOException("Выбранная папка изменилась.");
            keep=true;
            await Switch(path,token);
        }
        finally
        {
            if (!keep && Directory.Exists(dest)) Directory.Delete(dest,true);
        }
    }

    private static void VerifyAll(BuildCatalog build,CancellationToken token)
    {
        foreach (var name in build.Names)
        {
            token.ThrowIfCancellationRequested();
            BuildFiles.Verify(build,name);
        }
    }

    private async Task Switch(string path,CancellationToken token)
    {
        var original=Catalog;
        if (!Path.IsPathFullyQualified(path) || Path.GetPathRoot(path)?.Length!=3)
            throw new InvalidDataException("Выберите локальную папку.");
        if (!CanEdit || Connected && !EngineFree) throw new IOException("Остановите сессию перед сменой сборки.");
        await Task.Run(()=>
        {
            var target=BuildCatalog.Inspect(path);
            if (!EngineMonitor.Read(target).Free) throw new IOException("Обнаружен работающий процесс ядра.");
        },token);
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(original,Catalog) || !CanEdit || Connected && !EngineFree) throw new IOException("Состояние изменилось. Повторите проверку.");
        var previous=_prefs;
        if (!Store(_prefs with { Previous=original?.Root??"" })) throw new IOException("Не удалось сохранить путь для отката.");
        await LoadAsync(path);
        if (!string.Equals(Catalog?.Root,path,StringComparison.OrdinalIgnoreCase))
        {
            Store(previous);
            throw new IOException("Не удалось подключить сборку. "+Message);
        }
        _result="Подключено · "+Summary+". Запуск выполняется вручную на главной.";
    }

    private async Task Diagnostics(CancellationToken token)
    {
        if (Catalog is not { } current) throw new IOException("Сначала выберите папку сборки.");
        _result=await Task.Run(()=>
        {
            var build=BuildCatalog.Inspect(current.Root);
            var snapshot=EngineMonitor.Read(build);
            var errors=new System.Collections.Generic.List<string>();
            foreach (var name in build.Names)
            {
                token.ThrowIfCancellationRequested();
                try { BuildFiles.Verify(build,name); }
                catch(Exception e) { errors.Add(name+" · "+e.Message); }
            }
            var filters=new ServiceOptions(build.Root,build.Version).Values;
            var dbPath=Path.Combine(DataFolder,"zapgui.db");
            string db;
            try
            {
                using var connection=new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                {DataSource=dbPath,Mode=Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly,Pooling=false,DefaultTimeout=2}.ToString());
                connection.Open();
                using var command=connection.CreateCommand();
                command.CommandText="PRAGMA quick_check(1)";
                db=command.ExecuteScalar() as string=="ok" ? "проверка пройдена" :
                    "нарушена целостность. Сохраните копию файла базы перед восстановлением.";
            }
            catch(Exception) { db="проверка недоступна. Проверьте доступ к файлу."; }
            var passed=build.Names.Length-errors.Count;
            if(errors.Count>0) errors.Insert(0,"Проверьте, что архив полностью распакован. Выберите папку с service.bat и bin.");
            if(!snapshot.Free && !snapshot.Matched)errors.Insert(0,"Проверьте путь внешнего процесса перед запуском.");
            return $"Zapret {build.Version} · {build.Engine}\nПроверено конфигураций без ошибок · {passed}/{build.Names.Length}\n{snapshot.Status}\nGame Filter · {filters.Game}   IPSet · {filters.Ip}\nSQLite · {db}\n"+string.Join("\n",errors.Take(4));
        },token);
    }
}
