using Avalonia.Media;

namespace ZapGui.Desktop.ViewModels;

public sealed partial record Medal
{
    public IBrush Tint => new SolidColorBrush(Color.Parse(ColorCode));
}
public sealed partial class AchievementsViewModel
{
    public IBrush RankTint => new SolidColorBrush(Color.Parse(RankCode));
}
