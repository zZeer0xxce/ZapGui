using System;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using ReactiveUI;
using ZapGui.Desktop.Services;

namespace ZapGui.Desktop.ViewModels;

public sealed partial record Medal(string Name,string Description,string Tier,string ColorCode,string Points,
    string Status,double Progress,bool Earned,bool Secret);
public sealed partial class AchievementsViewModel : SectionViewModel
{
    private static readonly string[] Tiers = ["Обычное","Необычное","Особое","Редкое","Эпическое","Легендарное"];
    private static readonly string[] Tints = ["#B5B5C4","#5CE39A","#74A8FF","#C38AFF","#FF7583","#FFA958"];
    private static readonly string[] Ranks = ["E","D","C","B","A","S","SS"];
    private static readonly string[] RankColors = ["#B5B5C4","#5CE39A","#6BD8FF","#779AFF","#C38AFF","#FF7583","#FFD364"];
    private static readonly string[] Symbols = ["","✦","◆","☾","★","✿","♛","∞"];
    private Identity _profile = new("Void","","",true);
    private HomeViewModel? _home;
    private SessionLedger? _db;
    private AwardState? _state;
    private string _mode = "all", _name = "", _message = "";
    private int _symbol, _title;
    private bool _visible;
    private bool _pendingTest;
    private string[] _titles = [""];
    private Medal[] _all = [];
    public string Name => _profile.Name;
    public string Avatar => _profile.Avatar == "" ? StringInfo.GetNextTextElement(Name).ToUpperInvariant() : _profile.Avatar;
    public string Badge => _profile.Badge == "" ? "Без титула" : _profile.Badge;
    public string Rank => Ranks[_state?.Rank ?? 0];
    public string RankCode => RankColors[_state?.Rank ?? 0];
    public string LevelText => $"Уровень {_state?.Level ?? 1}";
    public string SidebarText => Visible ? LevelText + " · " + Rank : "Профиль";
    public string XP => $"{_state?.Progress ?? 0} / {AwardState.Cost(_state?.Level ?? 1)} XP";
    public double Percent => 100d*(_state?.Progress ?? 0)/AwardState.Cost(_state?.Level ?? 1);
    public string Lifetime => $"Всего {_state?.Total ?? 0} XP   ·   За время {_state?.Regular ?? 0} XP";
    public string Count => $"Открыто {_all.Count(x=>x.Earned)} из {_all.Length}";
    public string Message => _message;
    public bool HasMessage => _message != "";
    public bool Visible => _profile.Visible;
    public bool Editing { get; private set; }
    public bool Ready => _db != null && _home?.StorageReady == true;
    public bool All => _mode=="all";
    public bool Won => _mode=="won";
    public bool Secrets => _mode=="secrets";
    public bool Locked => _mode=="locked";
    public Medal[] Items => _all.Where((x,i) => All || (Secrets
        ? _state != null && i < _state.Goals.Length && _state.Goals[i].Secret
        : x.Earned == Won)).ToArray();
    public bool NoItems => Items.Length==0;
    public string NextName { get; private set; } = "Достижения";
    public string NextHint { get; private set; } = "Открыть коллекцию";
    public double NextPercent { get; private set; }
    public string DraftName { get=>_name; set{this.RaiseAndSetIfChanged(ref _name,value??"");Changed(nameof(PreviewName));} }
    public bool DraftVisible { get=>_visible; set=>this.RaiseAndSetIfChanged(ref _visible,value); }
    public string DraftAvatar => Symbols[_symbol] == "" ? "Авто" : Symbols[_symbol];
    public string DraftTitle => _titles[_title]=="" ? "Без титула" : _titles[_title];
    public ICommand Filter { get; }
    public ICommand Edit { get; }
    public ICommand Cancel { get; }
    public ICommand Save { get; }
    public ICommand Symbol { get; }
    public ICommand SelectTitle { get; }
    private readonly Avalonia.Threading.DispatcherTimer _popup = new() { Interval=TimeSpan.FromSeconds(4) };
    public bool Showing { get; private set; }
    public string Headline { get; private set; } = "";
    public string Detail { get; private set; } = "";
    private void HidePopup()
    {
        _popup.Stop();
        Showing=false;
        Changed(nameof(Showing));
    }

    internal AchievementsViewModel(Action<SectionViewModel> navigate) : base("Достижения","Профиль и коллекция",navigate)
    {
        InitStyle();
        _popup.Tick += (_,_)=>HidePopup();
        Filter = ReactiveCommand.Create<string>(s=>{ _mode=s; RefreshList(); });
        Edit = ReactiveCommand.Create(BeginEdit);
        Save = ReactiveCommand.Create(Commit);
        Cancel = ReactiveCommand.Create(()=>{ Editing=false; MessageTo(""); Changed(nameof(Editing)); });
        Symbol = ReactiveCommand.Create<string>(s=>{ _symbol=Step(_symbol,Symbols.Length,s); Changed(nameof(DraftAvatar)); });
        SelectTitle = ReactiveCommand.Create<string>(s=>{ _title=Step(_title,_titles.Length,s); Changed(nameof(DraftTitle)); });
    }

    private static int Step(int index,int length,string step) => (index+length+(step=="back"?-1:1))%length;
    private void Changed(params string[] names)
    {
        foreach (var n in names) this.RaisePropertyChanged(n);
    }
    private void RefreshList() => Changed(nameof(Items),nameof(NoItems),nameof(All),nameof(Won),nameof(Locked),nameof(Secrets),nameof(Count));
    private void MessageTo(string text) { _message=text; Changed(nameof(Message),nameof(HasMessage)); }
    private void IdentityChanged() => Changed(nameof(Name),nameof(Avatar),nameof(Badge),nameof(Visible),nameof(SidebarText),nameof(Editing));

    internal void Attach(HomeViewModel home)
    {
        _home=home;
        _db=home.Ledger;
        home.Rewards=this;
        if (_db==null) { MessageTo("База профиля недоступна."); return; }
        try { _profile=_db.ReadIdentity(); }
        catch (Exception) { _db=null; MessageTo("Не удалось открыть профиль SQLite."); return; }
        IdentityChanged();
        Sync(false);
    }

    internal bool HasWinterReward => _state?.Won.ContainsKey(WinterEvent.Id) == true;

    private void BeginEdit()
    {
        if (!Ready) return;
        _trimIndex=TrimIndex(_profile.Trim);
        _pinIndex=PinIndex(_profile.Pin);
        RefreshStyle();
        Editing=true;
        DraftName=Name;
        DraftVisible=Visible;
        _symbol=Math.Max(0,Array.IndexOf(Symbols,_profile.Avatar));
        _titles=_all.Where(m=>m.Earned).Select(m=>m.Name).Prepend("").ToArray();
        if (HasWinterReward) _titles = _titles.Append("Вестник 2027").ToArray();
        _title=Math.Max(0,Array.IndexOf(_titles,_profile.Badge));
        MessageTo("");
        Changed(nameof(Editing),nameof(DraftAvatar),nameof(DraftTitle));
    }
    private void Commit()
    {
        if (!Editing || !Ready || _db==null) return;
        var name=DraftName.Trim();
        if (name.Length is 0 or > 24 || name.Any(char.IsControl))
        { MessageTo("Введи никнейм длиной от 1 до 24 символов."); return; }
        if(!CanWear){MessageTo(PinHint);return;}
        var profile=new Identity(name,Symbols[_symbol],_titles[_title],DraftVisible,Trims[_trimIndex].Id,Pins[_pinIndex].Id);
        try { _db.SaveIdentity(profile); }
        catch (Exception) { MessageTo("Не удалось сохранить профиль. Проверь доступ к базе."); return; }
        _profile=profile;
        RefreshStyle();
        if (!Visible) HidePopup();
        Editing=false;
        IdentityChanged();
        MessageTo("");
    }

    private static string ProgressOf(Goal g) => g.Id=="anchor" ? $"{Math.Min(g.Value,g.Target)} / {g.Target} ч"
        : g.Id.StartsWith("hours",StringComparison.Ordinal)
        ? ActivityDays.Duration(g.Value)+" / "+ActivityDays.Duration(g.Target)
        : $"{Math.Min(g.Value,g.Target)} / {g.Target}";

    internal void Sync(bool announce=true,bool fullTest=false,bool windowOpen=false)
    {
        _pendingTest |= fullTest;
        if (_db==null || _home==null) return;
        if (!Ready) { MessageTo("Учёт приостановлен. Проверь доступ к базе."); Changed(nameof(Ready)); return; }
        var previous=_state?.Level ?? 1;
        AwardState data;
        try { data=_db.Award(_home.History,_pendingTest,DateTimeOffset.UtcNow,windowOpen); }
        catch (Exception) { MessageTo("Не удалось обновить награды. Повторим при следующем сохранении."); return; }
        _pendingTest=false;
        bool newlyEarned = !HasWinterReward && data.Won.ContainsKey(WinterEvent.Id);
        _state=data;
        RefreshStyle();
        if (newlyEarned) Changed(nameof(HasWinterReward));
        if (!Editing) MessageTo("");
        _all=data.Goals.Select(g=>
        {
            var earned=data.Won.TryGetValue(g.Id,out var stamp);
            var secret=g.Secret && !earned;
            return new Medal(secret?"Секретное достижение":g.Name,secret?"Условие откроется после получения":g.Hint,
                Tiers[g.Tier],Tints[g.Tier],$"+{g.Points} XP",
                earned ? "Получено "+DateTimeOffset.FromUnixTimeMilliseconds(stamp).ToLocalTime().ToString("dd.MM.yy")
                    : secret ? "Скрыто" : ProgressOf(g),
                earned?100:secret?0:100*g.Ratio,earned,secret);
        }).ToArray();
        var next=_all.Where(m=>!m.Earned && !m.Secret).OrderByDescending(m=>m.Progress).FirstOrDefault();
        NextName=next?.Name ?? (_all.All(m=>m.Earned)?"Коллекция собрана":"Секретные достижения");
        NextHint=next==null ? Count : next.Description+"   ·   "+next.Status;
        NextPercent=next?.Progress ?? 100d*_all.Count(m=>m.Earned)/_all.Length;
        RefreshList();
        Changed(nameof(Rank),nameof(RankCode),"RankTint",nameof(LevelText),nameof(SidebarText),nameof(XP),nameof(Percent),
            nameof(Lifetime),nameof(NextName),nameof(NextHint),nameof(NextPercent));
        if (!announce || !Visible || (data.Added.Length==0 && data.Level<=previous)) return;
        var earnedNow=data.Goals.Where(g=>data.Added.Contains(g.Id)).ToArray();
        var headline=earnedNow.Length switch { 0=>"Новый уровень",1=>earnedNow[0].Name,_=>$"Получено наград · {earnedNow.Length}" };
        var detail=earnedNow.Length>0?$"+{earnedNow.Sum(g=>g.Points)} XP":"";
        if (data.Level>previous) detail=(detail+"   "+LevelText+" · "+Rank).Trim();
        HidePopup();
        Headline=headline;
        Detail=detail;
        Showing=true;
        Changed(nameof(Headline),nameof(Detail),nameof(Showing));
        _popup.Start();
    }
}
