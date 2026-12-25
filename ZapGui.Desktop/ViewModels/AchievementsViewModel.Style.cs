using System.Linq;
using System;
using System.Windows.Input;
using ReactiveUI;

namespace ZapGui.Desktop.ViewModels;

public sealed partial class AchievementsViewModel
{
    private sealed record Trim(string Id,string Label,string Left,string Right);
    private sealed record Pin(string Id,string Glyph,string Label,string Required="");
    private static readonly Trim[] Trims=[
        new("","Без украшения","",""),new("spark","Искры","✦ "," ✦"),
        new("orbit","Орбита","◦ "," ◦"),new("bracket","Контур","「","」"),
        new("code","Код","< "," />"),new("wave","Волна","~ "," ~"),
        new("gem","Кристалл","◇ "," ◇")];
    private static readonly Pin[] Pins=[
        new("","","Без значка"),new("void","✧","Void"),new("moon","☾","Луна"),
        new("power","ϟ","Импульс","start"),new("scout","✥","Навигатор","configs"),
        new("lab","⚗","Лаборатория","test"),new("steady","⚓","Якорь","anchor"),
        new("veteran","♛","Ветеран","year")];
    private int _trimIndex,_pinIndex;
    private static int TrimIndex(string id)=>Math.Max(0,Array.FindIndex(Trims,t=>t.Id==id));
    private static int PinIndex(string id)=>Math.Max(0,Array.FindIndex(Pins,t=>t.Id==id));
    private static string Decorate(string name,Trim t)=>t.Left+name+t.Right;
    private bool Available(Pin pin)=>pin.Required=="" || _state?.Won.ContainsKey(pin.Required)==true;
    private Pin ActivePin=>Pins[PinIndex(_profile.Pin)];
    public string StyledName=>Decorate(Name,Trims[TrimIndex(_profile.Trim)]);
    public string PinGlyph=>Available(ActivePin)?ActivePin.Glyph:"";
    public string PinName=>ActivePin.Label;
    public bool HasPin=>PinGlyph!="";
    public string CompactName=>(HasPin?PinGlyph+"  ":"")+StyledName;
    public string TrimLabel=>Trims[_trimIndex].Label;
    public string PinLabel=>Pins[_pinIndex].Label;
    public bool CanWear=>Available(Pins[_pinIndex]);
    public string PinHint=>CanWear?"": "Откроется за достижение «"+_state?.Goals.FirstOrDefault(g=>g.Id==Pins[_pinIndex].Required)?.Name+"».";
    public string PreviewName=>(Pins[_pinIndex].Glyph==""?"":Pins[_pinIndex].Glyph+"  ")+Decorate(
        string.IsNullOrWhiteSpace(DraftName)?Name:DraftName.Trim(),Trims[_trimIndex]);
    public ICommand ChangeTrim {get;private set;}=null!;
    public ICommand ChangePin {get;private set;}=null!;
    private void InitStyle()
    {
        ChangeTrim=ReactiveCommand.Create<string>(s=>{_trimIndex=Step(_trimIndex,Trims.Length,s);RefreshStyle();});
        ChangePin=ReactiveCommand.Create<string>(s=>{_pinIndex=Step(_pinIndex,Pins.Length,s);RefreshStyle();});
    }
    private void RefreshStyle()=>Changed(nameof(TrimLabel),nameof(PinLabel),nameof(PreviewName),nameof(CanWear),
        nameof(PinHint),nameof(PinGlyph),nameof(PinName),nameof(HasPin),nameof(CompactName),nameof(StyledName));
}
