using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ZapGui.Desktop.Services;
using ZapGui.Desktop.ViewModels;

namespace ZapGui.Desktop.Views;
public partial class MainWindow
{
    private PixelPoint _normalPosition;
    private Size _normalSize;
    private WindowState _normalState;
    private void InitCompact(MainWindowViewModel vm)
    {
        Closing+=(_,_)=>SaveMini();
        vm.PropertyChanged+=(_,e)=>{if(e.PropertyName=="Current") Expand();};
        AddHandler(KeyDownEvent,(_,e)=>{
            if(e.Key==Key.M && e.KeyModifiers==KeyModifiers.Control && !e.Handled)
            { e.Handled=true; ToggleMini(); }
        },RoutingStrategies.Tunnel);
    }
    private void SaveMini()
    {
        if(!Mini.IsVisible || WindowState!=WindowState.Normal) return;
        try { (WorkspacePrefs.Current with { X=Position.X,Y=Position.Y,Pin=Topmost,Alpha=Opacity }).Save(); }
        catch { if(DataContext is MainWindowViewModel { Home:HomeViewModel h }) h.Toast.Show("Мини-режим","Не удалось сохранить положение окна.",true); }
    }
    internal void Expand()
    {
        if(!Mini.IsVisible) return;
        SaveMini();
        Mini.IsVisible=false;
        FullPanel.IsVisible=true;
        Header.Compact(false);
        Topmost=false;
        Opacity=1;
        WindowState=WindowState.Normal;
        CanResize=true;
        MinWidth=900; MinHeight=600;
        Width=_normalSize.Width; Height=_normalSize.Height;
        Position=_normalPosition;
        WindowState=_normalState;
    }
    internal void ToggleMini()
    {
        if(TourOverlay.IsVisible || NewsOverlay.IsVisible)return;
        if(Mini.IsVisible){ Expand(); return; }
        if(DataContext is not MainWindowViewModel { Home:HomeViewModel h } || h.IsBusy) return;
        var p=WorkspacePrefs.Current;
        _normalState=WindowState;
        WindowState=WindowState.Normal;
        _normalPosition=Position;
        _normalSize=new Size(double.IsFinite(Width)?Width:1100,double.IsFinite(Height)?Height:720);
        FullPanel.IsVisible=false;
        Mini.IsVisible=true;
        Header.Compact(true);
        CanResize=false;
        MinWidth=Width=360; MinHeight=Height=228;
        PinBox.IsChecked=Topmost=p.Pin;
        AlphaSlider.Value=Opacity=Math.Clamp(p.Alpha,0.55,1);
        var target=new PixelPoint(p.X??Position.X,p.Y??Position.Y);
        var screen=Screens.ScreenFromPoint(target)??Screens.ScreenFromWindow(this)??Screens.Primary;
        if(screen!=null)
        {
            var a=screen.WorkingArea;
            Position=new PixelPoint(Math.Clamp(target.X,a.X,Math.Max(a.X,a.Right-(int)(Width*screen.Scaling))),
                Math.Clamp(target.Y,a.Y,Math.Max(a.Y,a.Bottom-(int)(Height*screen.Scaling))));
        }
    }
    private void PinChanged(object? s,RoutedEventArgs e) { if(s is CheckBox b) Topmost=b.IsChecked==true; }
    private void AlphaChanged(object? s,Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    { if(Mini?.IsVisible==true) Opacity=Math.Clamp(e.NewValue,.55,1); }
}
