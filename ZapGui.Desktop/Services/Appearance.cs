using System;
using Avalonia;
using Avalonia.Media;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Services;

internal static class Appearance
{
    internal static Look Current { get; private set; } = new();
    internal static AchievementsViewModel? Profile { get; private set; }
    internal static event Action? Changed;
    private static SessionLedger? _store;
    internal static bool Snowing => Current.Snow ?? (DateTime.Today.Month == 12 ||
        (DateTime.Today.Month == 1 && DateTime.Today.Day <= 10));
    internal static bool Frost => Profile?.HasWinterReward == true;
    internal static void Refresh() => Changed?.Invoke();

    internal static void Initialize(SessionLedger? store, AchievementsViewModel profile)
    {
        Profile = profile;
        _store = store;
        try { Current = store?.ReadLook(AccentPalette.Current) ?? new Look(AccentPalette.Current); }
        catch (Exception) { _store = null; Current = new Look(AccentPalette.Current); }
        if (Current.Frame == 3 && !Frost) Current = Current with { Frame = 0 };
        Apply();
    }

    internal static string Change(Look look)
    {
        if (look.Frame == 3 && !Frost) return "Рамка пока закрыта.";
        if (_store == null) return "Настройки недоступны. Проверьте доступ к SQLite.";
        try { _store.SaveLook(look); }
        catch (Exception) { return "Не удалось записать оформление в SQLite."; }
        Current = look;
        var ok = AccentPalette.Current == look.Tone || AccentPalette.Select(look.Tone);
        Apply();
        return ok ? "Сохранено на этом устройстве" : "Тема сохранена. Цвет окна подтверждения не записан.";
    }

    private static void Apply()
    {
        AccentPalette.Apply(Current.Tone);
        Refresh();
    }
}
