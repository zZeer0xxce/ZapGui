using System;
using Avalonia.Controls;
using Avalonia.Threading;
using ZapGui.Desktop.Services;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class MainWindow
{
    private void StartAppearance(MainWindowViewModel vm, HomeViewModel home)
    {
        var rewards = vm.Achievements;
        Appearance.Initialize(home.Ledger, rewards);
        void UpdateSnow() => WinterSnow.IsVisible = Appearance.Snowing;
        void Observe()
        {
            UpdateSnow();
            if (!IsVisible || WindowState == WindowState.Minimized || rewards.HasWinterReward ||
                !WinterEvent.Eligible(DateTimeOffset.UtcNow, TimeZoneInfo.Local)) return;
            rewards.Sync(windowOpen: true);
            if (rewards.HasWinterReward) Appearance.Refresh();
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        timer.Tick += (_, _) => Observe();
        Activated += (_, _) => Observe();
        Appearance.Changed += UpdateSnow;
        Closed += (_, _) =>
        {
            timer.Stop();
            Appearance.Changed -= UpdateSnow;
        };
        Observe();
        timer.Start();
    }
}
