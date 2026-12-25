using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;

public partial class MainWindow
{
    private static string GuideMarker => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZapGui","welcome-v2.done");
    private sealed record GuideStep(SectionViewModel Page,string Icon,string Title,string Text);
    private GuideStep[] _guide=[];
    private int _guideIndex;
    private SectionViewModel? _guideOrigin;

    private void InitializeGuide(MainWindowViewModel vm)
    {
        AddHandler(KeyDownEvent,(_,e)=>
        {
            if(NewsOverlay.IsVisible && e.Key==Key.Escape){DismissNews();e.Handled=true;return;}
            if(!TourOverlay.IsVisible || e.KeyModifiers!=KeyModifiers.None)return;
            switch(e.Key)
            {
                case Key.Escape: EndGuide(true); break;
                case Key.Left: if(_guideIndex>0)ShowGuideStep(_guideIndex-1); break;
                case Key.Right: AdvanceGuide(); break;
                default: return;
            }
            e.Handled=true;
        },RoutingStrategies.Tunnel);
        bool guide=vm.Settings is InstallationViewModel {ManagedInstall:true} && !vm.HadProfile && !File.Exists(GuideMarker) && !File.Exists(NewsMarker);
        if(!guide && !NewsPending(vm))return;
        bool started=false;
        void TryStart()
        {
            if(started || !IsVisible || WindowState==WindowState.Minimized || !vm.InitialScan.IsCompleted ||
               vm.Home is not HomeViewModel {IsBusy:false} || TourOverlay.IsVisible)return;
            Activated-=OnActivated;
            started=true;
            if(guide && !File.Exists(GuideMarker))BeginGuide();
            else if(NewsPending(vm))ShowNews();
        }
        void OnActivated(object? sender,EventArgs args)=>Dispatcher.UIThread.Post(TryStart,DispatcherPriority.Background);
        Activated+=OnActivated;
        _=vm.InitialScan.ContinueWith(_=>Dispatcher.UIThread.Post(TryStart,DispatcherPriority.Background));
    }

    internal void BeginGuide()
    {
        if(NewsOverlay.IsVisible || TourOverlay.IsVisible || DataContext is not MainWindowViewModel vm ||
           vm.Home is not HomeViewModel {IsBusy:false} home)return;
        Expand();
        _guideOrigin=vm.Current;
        var connected=home.Installation.Connected;
        _guide=[
            new(vm.Home,"Zap","Добро пожаловать в ZapGui",
                "Пройдём по разделам приложения. За минуту вы узнаете, как выбрать конфигурацию, проверить связь и запустить сессию. Во время обучения Zapret не запускается."),
            new(vm.Settings,"Settings",connected?"Сборка подключена":"Подключите Zapret",
                connected?"ZapGui уже нашёл вашу сборку. В «Основных» можно проверить её снова или выбрать другую папку. Во вкладке «Оформление» меняются тема и эффекты."
                :"В «Основных» выберите папку, где лежит service.bat. Если сборки ещё нет, откройте «Обновления» и нажмите «Проверить Zapret». В конце экскурсии вернёмся сюда."),
            new(vm.Configurations,"Layers","Выберите конфигурацию",
                "Отметьте звёздочкой любимые варианты, чтобы быстрее их находить. Если не знаете, какой выбрать, сравните несколько вариантов в разделе «Тестирование»."),
            new(vm.Testing,"FlaskConical","Проверьте связь",
                "Быстрая проверка тестирует текущую конфигурацию. В выборочной можно сравнить несколько. Два успешных ответа сайта ещё не гарантируют воспроизведение видео или работу голосового чата."),
            new(vm.Home,"Power","Управляйте сессией",
                "Выберите конфигурацию под таймером и нажмите кнопку питания. Проверьте путь к сценарию перед подтверждением. Повторное нажатие остановит вашу сессию."),
            new(vm.Statistics,"ChartNoAxesColumn","Следите за прогрессом",
                "Здесь видны история сессий и календарь активности. В «Достижениях» можно посмотреть награды и изменить профиль, а в «Логах» найти причину ошибки запуска."),
            new(vm.Home,"PanelLeft","Всё под рукой",
                "Нажмите Ctrl + M для мини-режима. Если включено сворачивание в трей, крестик спрячет окно. Для полного выхода выберите «Выйти из ZapGui» в трее. Повторить обучение можно в «Настройки → Основные».")
        ];
        TourOverlay.IsVisible=true;
        ShowGuideStep(0);
    }

    private static T IconFor<T>(T current,string name) where T:struct,Enum => Enum.TryParse<T>(name,out var value)?value:current;

    private void ShowGuideStep(int index)
    {
        _guideIndex=index;
        var step=_guide[index];
        step.Page.Open.Execute(null);
        TourCard.VerticalAlignment=index==0?VerticalAlignment.Center:VerticalAlignment.Bottom;
        TourCard.HorizontalAlignment=index==0?HorizontalAlignment.Center:HorizontalAlignment.Right;
        TourTitle.Text=step.Title;
        TourStep.Text=$"ОБУЧЕНИЕ    {index+1} / {_guide.Length}";
        TourDescription.Text=step.Text;
        TourIcon.Kind=IconFor(TourIcon.Kind.GetValueOrDefault(),step.Icon);
        TourBack.IsVisible=index>0;
        TourNext.Content=index==0?"Начать":index<_guide.Length-1?"Далее":
            DataContext is MainWindowViewModel { Settings:InstallationViewModel { Connected:false } }?"К настройкам":"На главную";
        TourDots.Children.Clear();
        for(int i=0;i<_guide.Length;i++)
        {
            var dot=new Border{Width=i==index?24:8,Height=6,CornerRadius=new CornerRadius(3)};
            dot[!Border.BackgroundProperty]=new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(
                i<=index?"AccentLightBrush":"BorderHoverBrush");
            TourDots.Children.Add(dot);
        }
        TourNext.Focus();
    }

    private void PreviousGuide(object? sender,RoutedEventArgs e)
    {
        if(_guideIndex>0)ShowGuideStep(_guideIndex-1);
    }
    private void NextGuide(object? sender,RoutedEventArgs e)=>AdvanceGuide();
    private void AdvanceGuide()
    {
        if(_guideIndex+1<_guide.Length)ShowGuideStep(_guideIndex+1);
        else EndGuide(false);
    }
    private void SkipGuide(object? sender,RoutedEventArgs e)=>EndGuide(true);
    private void EndGuide(bool skipped)
    {
        TourOverlay.IsVisible=false;
        if(DataContext is not MainWindowViewModel vm)return;
        var destination=skipped?_guideOrigin:vm.Settings is InstallationViewModel { Connected:false }?vm.Settings:vm.Home;
        destination?.Open.Execute(null);
        _guideOrigin=null;
        MarkNews();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(GuideMarker)!);
            File.WriteAllText(GuideMarker,skipped?"skipped":"completed");
        }
        catch(Exception)
        {
            ((HomeViewModel)vm.Home).Toast.Show("Обучение","Не удалось сохранить отметку о прохождении.",warning:true);
        }
    }
}
