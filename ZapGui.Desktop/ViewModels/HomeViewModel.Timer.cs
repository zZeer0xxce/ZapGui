using System;
using ReactiveUI;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class HomeViewModel
{
    private long? _stopAt;
    public string TimerLabel => _stopAt is long end ? "Осталось " + Format(TimeSpan.FromSeconds(Math.Max(0,(end-Environment.TickCount64+999)/1000))) : "Таймер";
    public bool TimerActive => _stopAt.HasValue;

    internal void SetStopTimer(int minutes)
    {
        if (minutes is <0 or >1440 || (minutes>0 && (!IsRunning || IsBusy))) return;
        _stopAt = minutes==0 ? null : Environment.TickCount64+minutes*60000L;
        this.RaisePropertyChanged(nameof(TimerActive));
        this.RaisePropertyChanged(nameof(TimerLabel));
    }

    internal bool CheckStopTimer(long now)
    {
        if (_stopAt is not long end || IsBusy || !IsRunning) return false;
        this.RaisePropertyChanged(nameof(TimerLabel));
        if (now<end) return false;
        SetStopTimer(0);
        _ = StopAsync();
        return true;
    }
}
