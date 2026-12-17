using Microsoft.Extensions.DependencyInjection;
using ZapGui.Desktop.ViewModels;
using ZapGui.Desktop.Views;

namespace ZapGui.Desktop.Services;

public static class ServiceRegistration
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services)
    {
        services.AddSingleton<MainWindowViewModel>();

        services.AddSingleton<MainWindow>(provider => new MainWindow
        {
            DataContext = provider.GetRequiredService<MainWindowViewModel>()
        });

        return services;
    }
}