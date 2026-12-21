using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.Controls;

public sealed class AccentPicker : StackPanel
{
    private readonly TextBlock _label = new();
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = 10 };

    public AccentPicker()
    {
        AccentPalette.Load();
        Spacing = 12;
        Children.Add(_label);
        Children.Add(_row);
        for (int i = 0; i < AccentPalette.Names.Length; i++)
        {
            var id = i;
            var button = new Button
            {
                Content = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(Color.Parse(AccentPalette.Hex[i]))
                },
                Width = 44, Height = 44, Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(22)
            };
            ToolTip.SetTip(button, AccentPalette.Names[i]);
            Avalonia.Automation.AutomationProperties.SetName(button, AccentPalette.Names[i]);
            button.Click += (_, _) => Refresh(AccentPalette.Select(id));
            _row.Children.Add(button);
        }
        Refresh(true);
    }

    private void Refresh(bool saved)
    {
        var index = AccentPalette.Current;
        _label.Text = AccentPalette.Names[index] + (saved ? "" : " · не удалось сохранить выбор");
        for (int i = 0; i < _row.Children.Count; i++)
        {
            var b = (Button)_row.Children[i];
            b.BorderThickness = new Thickness(2);
            b.BorderBrush = i == index ? new SolidColorBrush(Color.Parse(AccentPalette.Hex[i])) : Brushes.Transparent;
            b.Background = Brushes.Transparent;
        }
    }
}
