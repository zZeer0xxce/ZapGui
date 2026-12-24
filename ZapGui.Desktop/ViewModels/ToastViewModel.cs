using System;
using System.Windows.Input;
using Avalonia.Threading;
using ReactiveUI;

namespace ZapGui.Desktop.ViewModels;

public sealed class ToastViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer = new();
    private bool _visible;
    public bool Visible
    {
        get => _visible;
        private set => this.RaiseAndSetIfChanged(ref _visible, value);
    }

    public string Title { get; private set; } = "";
    public string Detail { get; private set; } = "";
    public bool Warning { get; private set; }
    public bool Success { get; private set; }
    public bool Info => !Warning && !Success;
    public ICommand Dismiss { get; }

    public ToastViewModel()
    {
        _timer.Tick += (_, _) => Hide();
        Dismiss = ReactiveCommand.Create(Hide);
    }

    internal void Hide()
    {
        _timer.Stop();
        Visible = false;
    }

    internal void Show(string title, string detail, bool warning = false, bool success = false)
    {
        _timer.Stop();
        Controls.Inbox.Record(title,detail,warning);
        Title = title;
        Detail = detail;
        Warning = warning;
        Success = success;
        this.RaisePropertyChanged(nameof(Title));
        this.RaisePropertyChanged(nameof(Detail));
        this.RaisePropertyChanged(nameof(Warning));
        this.RaisePropertyChanged(nameof(Success));
        this.RaisePropertyChanged(nameof(Info));
        Visible = true;
        _timer.Interval = TimeSpan.FromSeconds(warning ? 7 : 3.5);
        _timer.Start();
    }
}
