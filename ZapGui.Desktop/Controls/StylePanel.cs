using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.Controls;

public sealed class StylePanel : StackPanel
{
    private readonly List<Action> _refresh = new();
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox _snow = new() { Content = "Падающий снег" };
    private readonly CheckBox _motion = new() { Content = "Анимация украшений и фона Galaxy" };
    private static Look Current => Appearance.Current;

    public StylePanel()
    {
        Spacing = 16;
        var preview = Card("Персонализация 2.0");
        var grid = new Grid { Height = 122, ClipToBounds = true };
        grid.Children.Add(new Ornament { Role = "backdrop" });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center };
        var avatar = new TextBlock { FontSize = 29, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var frame = new Grid { Width = 90, Height = 90 };
        frame.Children.Add(new Border { CornerRadius = new CornerRadius(36), Width = 72, Height = 72,
            Background = Brush.Parse("#241D31"), Child = avatar });
        frame.Children.Add(new Ornament());
        row.Children.Add(frame);
        var name = new TextBlock { FontSize = 19, FontWeight = FontWeight.SemiBold, MaxWidth = 250, TextTrimming = TextTrimming.CharacterEllipsis };
        var badge = new TextBlock { MaxWidth = 250, TextTrimming = TextTrimming.CharacterEllipsis };
        row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 5, Children = { name, badge } });
        grid.Children.Add(row);
        var power = new Grid { Width = 108, Height = 108, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,0,15,0) };
        var icon = new TextBlock { Text = "⏻", FontSize = 38, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        power.Children.Add(new Border { Width=88, Height=88, CornerRadius=new CornerRadius(44), BorderThickness=new Thickness(2), Child=icon });
        power.Children.Add(new Ornament { Role = "power" });
        grid.Children.Add(power);
        preview.Children.Add(grid);
        _refresh.Add(() =>
        {
            var profile = Appearance.Profile;
            name.Text = profile?.Name ?? "Void";
            badge.Text = profile?.Badge ?? "Без титула";
            avatar.Text = profile?.Avatar ?? "V";
            ((Border)frame.Children[0]).Background = Brush.Parse(Current.Tone == ThemeColors.Frost ? "#DFEDFF" : Current.Tone == ThemeColors.Amoled ? "#000000" : "#241D31");
            badge.Foreground = avatar.Foreground = icon.Foreground = ((Border)power.Children[0]).BorderBrush = Brush.Parse(AccentPalette.Hex[Current.Tone]);
        });
        var themes = Card("Тема");
        Options(themes, AccentPalette.Names, () => Current.Tone,
            i => Current with { Tone=i }, true);
        var description = Label(themes,"");
        string[] descriptions = ["Стандартная тема", "Глубокий синий", "Северное сияние", "Тёмно-красная", "Золотисто-оранжевая", "Нежно-розовая", "Холодная светлая", "Чёрный фон и нейтральные акценты", "Звёзды и космические туманности"];
        _refresh.Add(() => description.Text = AccentPalette.Names[Current.Tone] + "  ·  " + descriptions[Current.Tone]);
        var decorations = Card("Профиль и кнопка запуска");
        Label(decorations,"Рамка аватара");
        Options(decorations,["Без рамки","Орбита","Солнце","Морозное сияние"],()=>Current.Frame,i=>Current with {Frame=i});
        Label(decorations,"Фон профиля");
        Options(decorations,["Классика","Волны","Звёзды"],()=>Current.Backdrop,i=>Current with {Backdrop=i});
        Label(decorations,"Кнопка запуска");
        Options(decorations,["Классика","Орбита","Корона"],()=>Current.Power,i=>Current with {Power=i});
        Label(decorations,"Аватар и титул можно изменить в разделе «Достижения».");
        var effects = Card("Эффекты");
        foreach (var check in new[] { _motion, _snow })
        {
            check.Classes.Add("voidCheck");
            effects.Children.Add(check);
        }
        _motion.Click += (_,_)=>Save(Current with {Animate=_motion.IsChecked==true});
        _snow.Click += (_,_)=>Save(Current with {Snow=_snow.IsChecked==true});
        var season = Secondary("По сезону");
        season.Click += (_,_)=>Save(Current with {Snow=null});
        var reset = Secondary("Сбросить оформление");
        reset.Click += (_,_)=>Save(new Look());
        var hint = Label(effects,"");
        effects.Children.Add(new WrapPanel { Children = { season, reset } });
        effects.Children.Add(_message);
        _refresh.Add(() =>
        {
            _snow.IsChecked = Appearance.Snowing;
            _motion.IsChecked = Current.Animate;
            hint.Text = Current.Snow == null ? "Снег по сезону · с 1 декабря по 10 января" : "Снег · ручной режим";
        });
        Refresh();
    }

    private StackPanel Card(string title)
    {
        var panel = new StackPanel { Spacing = 10 };
        var heading = new TextBlock { Text = title };
        heading.Classes.Add("heading");
        panel.Children.Add(heading);
        var card = new Border { Child = panel, Padding = new Thickness(18) };
        card.Classes.Add("card-large");
        Children.Add(card);
        return panel;
    }

    private static TextBlock Label(StackPanel panel,string text)
    {
        var label = new TextBlock { Text=text, TextWrapping=TextWrapping.Wrap };
        label.Classes.Add("secondary");
        panel.Children.Add(label);
        return label;
    }

    private static Button Secondary(string label)
    {
        var b = new Button { Content = label, Margin = new Thickness(0,0,7,6), Padding = new Thickness(13,9) };
        b.Classes.Add("secondary");
        return b;
    }

    private void Options(StackPanel panel,string[] titles,Func<int> selected,Func<int,Look> change,bool tones=false)
    {
        var wrap = new WrapPanel();
        panel.Children.Add(wrap);
        for(int i=0;i<titles.Length;i++)
        {
            int id=i;
            var button = Secondary(titles[i]);
            if (tones)
                button.Content = new StackPanel { Orientation=Orientation.Horizontal, Spacing=8, Children={
                    new Border { Width=13,Height=13,CornerRadius=new CornerRadius(7),Background=Brush.Parse(AccentPalette.Hex[id]) },
                    new TextBlock { Text=titles[id] } } };
            button.Click += (_,_)=>Save(change(id));
            wrap.Children.Add(button);
            _refresh.Add(() =>
            {
                if (!tones && id==3)
                {
                    button.IsEnabled = Appearance.Frost;
                    button.Content = Appearance.Frost ? titles[id] : "Секретная рамка";
                }
                bool active = selected()==id;
                var hex = AccentPalette.Hex[Current.Tone];
                bool light = Current.Tone == ThemeColors.Frost;
                button.BorderBrush = Brush.Parse(active ? hex : light ? "#BDCEE5" : "#393542");
                button.Background = Brush.Parse(active ? "#30"+hex[1..] : light ? "#F5F9FF" : Current.Tone == ThemeColors.Amoled ? "#000000" : "#15151C");
                button.BorderThickness = new Thickness(1);
            });
        }
    }

    private void Save(Look look)
    {
        _message.Text = Appearance.Change(look);
        Refresh();
    }

    private void Refresh() { foreach(var update in _refresh) update(); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Appearance.Changed += Refresh;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Appearance.Changed -= Refresh;
        base.OnDetachedFromVisualTree(e);
    }
}
