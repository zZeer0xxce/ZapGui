using System;
using System.Windows.Input;
using ReactiveUI;

namespace ZapGui.Desktop.ViewModels;

public sealed class SectionViewModel : ViewModelBase
{
    private bool _isActive;

    public string Title { get; }
    public string Description { get; }
    public ICommand Open { get; }

    public bool IsActive
    {
        get => _isActive;
        internal set => this.RaiseAndSetIfChanged(ref _isActive, value);
    }

    internal SectionViewModel(string title, string description, Action<SectionViewModel> navigate)
    {
        Title = title;
        Description = description;
        Open = ReactiveCommand.Create(() => navigate(this));
    }
}
