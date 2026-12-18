using System.Windows.Input;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    private bool _isCollapsed = SidebarPreferences.ReadCollapsed();
    private bool _saveFailed;
    private SectionViewModel _current;

    public string Title => "ZapGui";
    public SectionViewModel Home { get; }
    public SectionViewModel Configurations { get; }
    public SectionViewModel Testing { get; }
    public SectionViewModel Statistics { get; }
    public SectionViewModel Achievements { get; }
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
        Home = new("Главная", "Здесь появятся кнопка запуска, таймер сессии и выбор конфигурации.", Navigate);
        Configurations = new("Конфигурации", "Здесь можно будет выбрать стратегию и добавить её в избранное.", Navigate);
        Testing = new("Тестирование", "Здесь можно будет сравнить конфигурации для текущей сети.", Navigate);
        Statistics = new("Статистика", "Здесь появятся график активности и история сессий.", Navigate);
        Achievements = new("Достижения", "Здесь появятся профиль, уровень и коллекция наград.", Navigate);
        Logs = new("Логи", "Здесь появятся события приложения и сообщения об ошибках.", Navigate);
        Settings = new("Настройки", "Здесь можно будет выбрать папку Zapret и настроить оформление.", Navigate);

        _current = Home;
        Home.IsActive = true;
        ToggleSidebar = ReactiveCommand.Create(Toggle);
    }

    private void Navigate(SectionViewModel next)
    {
        if (Current == next)
            return;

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
