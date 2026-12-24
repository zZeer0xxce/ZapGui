using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.Controls;

public sealed class AutomationPanel : StackPanel
{
    private readonly CheckBox _login, _hidden, _run, _keys, _icon, _dot;
    private readonly TextBox _delay;
    private readonly TextBox[] _shortcuts=new TextBox[4];
    private readonly TextBlock _message=new() { TextWrapping=TextWrapping.Wrap };
    public AutomationPanel()
    {
        Spacing=14;
        StackPanel Card(string title)
        {
            var items=new StackPanel { Spacing=9 };
            var header=new TextBlock { Text=title };
            header.Classes.Add("heading");
            items.Children.Add(header);
            var border=new Border { Child=items,Padding=new Thickness(18) };
            border.Classes.Add("card-large");
            Children.Add(border);
            return items;
        }
        CheckBox Check(StackPanel box,string title)
        {
            var check=new CheckBox { Content=title };
            check.Classes.Add("voidCheck");
            box.Children.Add(check);
            return check;
        }
        void Note(StackPanel box,string text)
        {
            var note=new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap };
            note.Classes.Add("secondary");
            box.Children.Add(note);
        }
        TextBox Input(StackPanel box,string name)
        {
            var line=new Grid { ColumnDefinitions=new ColumnDefinitions("*,182") };
            line.Children.Add(new TextBlock { Text=name, VerticalAlignment=VerticalAlignment.Center });
            var value=new TextBox { MaxLength=30,VerticalContentAlignment=VerticalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(value,name);
            value.Classes.Add("profile");
            var border=new Border { CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),Child=value };
            border.Bind(Border.BackgroundProperty,border.GetResourceObservable("BackgroundBrush"));
            border.Bind(Border.BorderBrushProperty,border.GetResourceObservable("BorderBrush"));
            Grid.SetColumn(border,1);
            line.Children.Add(border);
            box.Children.Add(line);
            return value;
        }
        var launch=Card("Запуск");
        _login=Check(launch,"Запускать ZapGui при входе в Windows");
        _hidden=Check(launch,"Открывать ZapGui в трее");
        _run=Check(launch,"Запрашивать запуск последней успешной конфигурации");
        _delay=Input(launch,"Задержка запуска Zapret, с (0–300)");
        Note(launch,"При каждом открытии приложения для запуска Zapret потребуется подтверждение. После переноса папки заново сохраните настройки автозапуска.");
        var keys=Card("Горячие клавиши");
        _keys=Check(keys,"Включить глобальные сочетания");
        string[] labels=["Запустить или остановить","Перезапустить","Показать или скрыть окно","Открыть журнал"];
        for(int i=0;i<4;i++) _shortcuts[i]=Input(keys,labels[i]);
        Note(keys,"Ctrl, Alt или Shift + латинская буква или цифра. Оставьте поле пустым, чтобы отключить действие.");
        var icons=Card("Иконки");
        _icon=Check(icons,"Синхронизировать иконку с темой");
        _dot=Check(icons,"Показывать состояние сессии на значке");
        var save=new Button { Content="Сохранить", HorizontalAlignment=HorizontalAlignment.Left };
        save.Classes.Add("primary");
        save.Click+=(_,_)=>Save();
        Children.Add(save);
        Children.Add(_message);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var service=Automation.Instance;
        var cfg=service?.Settings ?? new AutomationSettings();
        _login.IsChecked=cfg.StartWindows;
        _hidden.IsChecked=cfg.StartHidden;
        _run.IsChecked=cfg.StartSession;
        _delay.Text=cfg.Delay.ToString();
        _keys.IsChecked=cfg.Keys;
        _icon.IsChecked=cfg.ThemeIcon;
        _dot.IsChecked=cfg.StatusDot;
        for(int i=0;i<4;i++) _shortcuts[i].Text=cfg.Shortcuts[i];
        _message.Text=service?.Warning ?? "Автоматизация недоступна.";
    }
    private void Save()
    {
        if(Automation.Instance is not {} service) return;
        if(!int.TryParse(_delay.Text,out int delay)) { _message.Text="Укажите число секунд от 0 до 300.";return; }
        string Key(int i)=>_shortcuts[i].Text?.Trim() ?? "";
        try
        {
            _message.Text=service.Apply(new AutomationSettings(_login.IsChecked==true,_hidden.IsChecked==true,
                _run.IsChecked==true,delay,_keys.IsChecked==true,Key(0),Key(1),Key(2),Key(3),_icon.IsChecked==true,_dot.IsChecked==true));
        }
        catch(Exception ex) { _message.Text="Не сохранено. "+ex.Message; }
    }
}
