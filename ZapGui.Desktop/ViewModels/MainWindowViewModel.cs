using System.Windows.Input;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    private bool _isCollapsed = SidebarPreferences.ReadCollapsed();
    private bool _saveFailed;
    private SectionViewModel _current;

    internal System.Threading.Tasks.Task InitialScan { get; }
    internal bool HadProfile { get; } = System.IO.File.Exists(System.IO.Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"ZapGui","zapgui.db"));
    public string Title => "ZapGui";
    public SectionViewModel Home { get; }
    public SectionViewModel Configurations { get; }
    public SectionViewModel Testing { get; }
    public SectionViewModel Statistics { get; }
    public AchievementsViewModel Achievements { get; }
    public SectionViewModel Logs { get; }
    public SectionViewModel Settings { get; }
    public ICommand ToggleSidebar { get; }

    public SectionViewModel Current
    {
        get => _current;
        private set => this.RaiseAndSetIfChanged(ref _current, value);
    }

    public bool IsCollapsed
    {
        get => _isCollapsed;
        private set => this.RaiseAndSetIfChanged(ref _isCollapsed, value);
    }

    public bool SaveFailed
    {
        get => _saveFailed;
        private set => this.RaiseAndSetIfChanged(ref _saveFailed, value);
    }

    public MainWindowViewModel()
    {


        Achievements = new AchievementsViewModel(Navigate);
        var journal = new LogsViewModel(Navigate);
        Logs = journal;
        var installation = new InstallationViewModel(Navigate);
        Settings = installation;
        installation.Log = journal.Add;

        var home = new HomeViewModel(Navigate, Achievements.Open, installation);
        Home = home;
        Achievements.Attach(home);
        Statistics = new StatisticsViewModel(Navigate, home);
        home.OpenStatistics = Statistics.Open;
        home.Log = journal.Add;
        installation.ReleaseToast=home.Toast;
        Testing = new TestingViewModel(Navigate, home);
        Achievements.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Achievements.Showing) && Achievements.Showing)
                Controls.Inbox.Record(Achievements.Headline, Achievements.Detail);
        };
        Configurations = new ConfigurationsViewModel(Navigate, home);
        _current = Home;
        Home.IsActive = true;
        ToggleSidebar = ReactiveCommand.Create(Toggle);
        var date = System.DateTime.Today;
        var calendarTimer = new Avalonia.Threading.DispatcherTimer { Interval = System.TimeSpan.FromMinutes(1) };
        calendarTimer.Tick += (_, _) =>
        {
            if (date == System.DateTime.Today) return;
            date = System.DateTime.Today;
            home.UpdateDay();
            Achievements.Sync();
            if (Statistics.IsActive) ((StatisticsViewModel)Statistics).Refresh();
        };
        calendarTimer.Start();
        InitialScan = installation.LoadAsync(null);
    }

    private void Navigate(SectionViewModel next)
    {
        if (Home is HomeViewModel { TestingNow: true }) return;
        if (next == Configurations || next == Testing) ((TestingViewModel)Testing).CheckProfile();
        if (Current == next)
            return;

        if (next == Home) ((HomeViewModel)Home).UpdateDay();
        Current.IsActive = false;
        Current = next;
        Current.IsActive = true;
    }

    private void Toggle()
    {
        IsCollapsed = !IsCollapsed;
        SaveFailed = !SidebarPreferences.SaveCollapsed(IsCollapsed);
    }
}
