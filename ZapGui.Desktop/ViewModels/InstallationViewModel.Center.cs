using System;
using System.Diagnostics;
using System.Threading;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class InstallationViewModel
{
    internal ToastViewModel? ReleaseToast {get;set;}
    internal bool JumpToUpdates {get;set;}
    private static string Last(long time)=>time<=0 || time>253402300799?"Ещё не проверяли":
        "Проверено "+DateTimeOffset.FromUnixTimeSeconds(time).ToLocalTime().ToString("dd.MM.yyyy · HH:mm");
    public string AppChecked=>Last(_prefs.AppTime);
    public string FlowChecked=>Last(_prefs.FlowTime);
    public string LocalApp=>DesktopUpdate.Current;
    public string LocalFlow=>Catalog?.Version??"Не подключён";
    public string LatestApp=>_appRelease?.Version??_prefs.AppVersion??"—";
    public string LatestFlow=>_flowRelease?.Version??_prefs.FlowVersion??"—";
    public bool NewFlow=>_flowRelease!=null && (Catalog==null || Version.TryParse(Catalog.Version,out var local) && Version.Parse(_flowRelease.Version)>local);
    public string AppNotes=>_appRelease?.Notes??"";
    public string FlowNotes=>_flowRelease?.Notes??"";
    public bool ShowAppNotes=>AppNotes.Length>0;
    public bool ShowFlowNotes=>FlowNotes.Length>0;
    public bool Transferring {get;private set;}
    public bool UnknownLength {get;private set;}
    public double TransferPercent {get;private set;}
    public string TransferLabel {get;private set;}="";
    private void TransferChanged()
    {
        this.RaisePropertyChanged(nameof(Transferring));
        this.RaisePropertyChanged(nameof(TransferLabel));
        this.RaisePropertyChanged(nameof(TransferPercent));
        this.RaisePropertyChanged(nameof(UnknownLength));
    }
    private Action<long,long?> Track(string title)
    {
        var owner=_operation;
        var clock=Stopwatch.StartNew();
        long last=-150;
        Transferring=true;
        TransferLabel=title+" · Подключение…";
        TransferPercent=0;
        UnknownLength=true;
        TransferChanged();
        IProgress<(long Bytes,long? Total,double Seconds)> progress=new Progress<(long Bytes,long? Total,double Seconds)>(p=>
        {
            if(owner==null || owner!=_operation || !Transferring)return;
            UnknownLength=p.Total is not >0;
            TransferPercent=UnknownLength?0:Math.Min(100,p.Bytes*100d/p.Total!.Value);
            var amount=UnknownLength?$"{p.Bytes/1048576d:F1} МБ":$"{TransferPercent:F0}%   ·   {p.Bytes/1048576d:F1} / {p.Total/1048576d:F1} МБ";
            TransferLabel=$"{title}   ·   {amount}   ·   {p.Bytes/1048576d/Math.Max(.01,p.Seconds):F1} МБ/с";
            TransferChanged();
        });
        return (n,total)=>
        {
            var now=clock.ElapsedMilliseconds;
            if(n!=total && now-last<150)return;
            last=now;
            progress.Report((n,total,clock.Elapsed.TotalSeconds));
        };
    }
    private void EndTransfer()
    {
        Transferring=false;
        TransferChanged();
    }
    private void Remember(bool flow,ReleaseInfo release)
    {
        var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var notify=flow?NewFlow && Catalog!=null && _prefs.FlowNotice!=release.Version:
            NewDesktop && _prefs.AppNotice!=release.Version;
        var next=flow?_prefs with {FlowTime=now,FlowVersion=release.Version,FlowNotice=notify?release.Version:_prefs.FlowNotice}
            :_prefs with {AppTime=now,AppVersion=release.Version,AppNotice=notify?release.Version:_prefs.AppNotice};
        if(notify)
        {
            var title=flow?"Доступно обновление Zapret":"Доступно обновление ZapGui";
            var detail="v"+release.Version+" · Настройки → Обновления";
            if(ReleaseToast is {Visible:false})ReleaseToast.Show(title,detail);
            else Controls.Inbox.Record(title,detail);
        }
        Store(next);
    }
}
