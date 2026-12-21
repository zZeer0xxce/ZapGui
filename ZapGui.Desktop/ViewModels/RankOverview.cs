using System;
using System.Globalization;
using Avalonia.Media;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed record RankStep(string Code, string Levels, string Required, string Status,
    IBrush Tint, IBrush BadgeFill, bool Current);

public sealed record RankOverview(string Rank, IBrush Tint, string Level, string Target,
    string ProgressText, double Percent, RankStep[] Steps);

public sealed partial class AchievementsViewModel
{
    internal RankOverview GetRankOverview()
    {
        static string Number(long n) => n.ToString("N0", CultureInfo.GetCultureInfo("ru-RU"));
        var current = _state?.Rank ?? 0;
        long total = _state?.Total ?? 0;
        var steps = new RankStep[Ranks.Length];
        for (int i = 0; i < steps.Length; i++)
        {
            var color = Color.Parse(RankColors[i]);
            var first = AwardState.RankStart(i);
            var levels = i == steps.Length - 1 ? $"{first}+" : $"{first}–{AwardState.RankStart(i + 1) - 1}";
            var status = i == current ? "Текущий" : i < current ? "Пройден" : i == current + 1 ? "Следующий" : "";
            steps[i] = new RankStep(Ranks[i], levels, Number(AwardState.RankThreshold(i)), status,
                new SolidColorBrush(color), new SolidColorBrush(Color.FromArgb(32, color.R, color.G, color.B)), i == current);
        }
        var target = "Максимальный ранг";
        var text = $"Всего {Number(total)} XP";
        double percent = 100;
        if (current < steps.Length - 1)
        {
            long start = AwardState.RankThreshold(current);
            long next = AwardState.RankThreshold(current + 1);
            target = $"До ранга {Ranks[current + 1]} осталось {Number(next - total)} XP";
            text = $"В этом ранге  {Number(total - start)} / {Number(next - start)} XP";
            percent = Math.Clamp(100d * (total - start) / (next - start), 0, 100);
        }
        return new RankOverview(Rank, RankTint, LevelText, target, text, percent, steps);
    }
}
