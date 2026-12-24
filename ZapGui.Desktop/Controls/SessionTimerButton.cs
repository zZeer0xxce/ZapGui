using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Controls;

public sealed class SessionTimerButton : Button
{
    public SessionTimerButton()
    {
        Classes.Add("secondary");
        FontSize=13;
        Padding=new Thickness(12,4);
        Height=34;
        var panel=new StackPanel { Spacing=10, Width=278 };
        var menu=new Flyout { Content=panel };
        Flyout=menu;
        var heading=new TextBlock { Text="Остановить сессию через", FontWeight=Avalonia.Media.FontWeight.SemiBold };
        panel.Children.Add(heading);
        var presets=new StackPanel { Orientation=Orientation.Horizontal, Spacing=5 };
        panel.Children.Add(presets);
        var field=new TextBox { PlaceholderText="1–1440 мин", Width=138, MaxLength=4 };
        var error=new TextBlock { Text="Введите от 1 до 1440 минут", IsVisible=false };
        void Schedule(int minutes)
        {
            if(DataContext is HomeViewModel home) home.SetStopTimer(minutes);
            menu.Hide();
        }
        Button Action(string title,Action click)
        {
            var b=new Button { Content=title, Padding=new Thickness(9,4), FontSize=13,Height=35 };
            b.Classes.Add("secondary");
            b.Click+=(_,_)=>click();
            return b;
        }
        foreach(var n in new[]{15,30,60,120})
            presets.Children.Add(Action(n<60?n+" мин":n/60+" ч",()=>Schedule(n)));
        var input=new StackPanel { Orientation=Orientation.Horizontal, Spacing=8 };
        input.Children.Add(field);
        input.Children.Add(Action("Установить",()=>{
            if(int.TryParse(field.Text,out var n) && n is >=1 and <=1440) Schedule(n);
            else error.IsVisible=true;
        }));
        panel.Children.Add(input);
        panel.Children.Add(error);
        var cancel=Action("Отменить таймер",()=>Schedule(0));
        panel.Children.Add(cancel);
        menu.Opening+=(_,_)=>{error.IsVisible=false; cancel.IsVisible=DataContext is HomeViewModel {TimerActive:true};};
    }
}
