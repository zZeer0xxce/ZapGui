using ReactiveUI;
using ZapGui.Desktop.Services;
using ZapGui.Desktop.ViewModels;

int count = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {++count}  {name}");
}
ProbeScore Row(params int[] samples) => new("fixture", samples, DateTimeOffset.UtcNow);
var ledgerFolder = Directory.CreateTempSubdirectory("ZapGuiLedger-").FullName;
try
{
    var dbFile = Path.Combine(ledgerFolder, "zapgui.db");
    var ledger = new SessionLedger(dbFile);
    var midnight = new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds();
    var days = new Dictionary<DateOnly,long>();
    var jan = new DateOnly(2026,1,1);
    ActivityDays.Add(days,midnight+2000,3000,TimeZoneInfo.Utc);
    Check(days[jan] == 2000 && days[jan.AddDays(-1)] == 1000,"split year boundary");
    ActivityDays.Add(days,midnight+3600000,1500,TimeZoneInfo.Utc);
    Check(days.Values.Sum()==4500,"exclude idle gap");
    Check(ActivityDays.Streak(days,jan.AddDays(1))==(2,2),"yesterday streak");
    Check(ActivityDays.Streak(days,jan.AddDays(2))==(0,2),"broken streak");
    var local = TimeZoneInfo.CreateCustomTimeZone("fixture",TimeSpan.FromHours(3),"fixture","fixture");
    var shifted = new Dictionary<DateOnly,long>();
    ActivityDays.Add(shifted,midnight-10800000+2000,3000,local);
    Check(shifted[jan]==2000 && shifted.Count==2,"local midnight");
    var disk = new SessionLedger(Path.Combine(ledgerFolder,"days.db"));
    disk.Save("id","first",midnight-1000,midnight+3600000,4500,false,days);
    var rollback = false;
    try { disk.Save("id","first",midnight-1000,midnight+3600001,4501,true,days); }
    catch (InvalidDataException) { rollback = true; }
    var readback = disk.ReadRows().Single();
    Check(rollback && readback.Duration==4500 && !readback.Done && readback.Days[jan]==3500,"atomic daily data");
    Check(readback.Days.Values.Sum()==readback.Duration,"checkpoint day total");
    Check(ledger.Summary().Count == 0, "fresh history");
    ledger.Save("one", "user's profile", 0, 0, 0, false);
    ledger.Save("one", "user's profile", 0, 30000, 30000, false);
    var snapshot = new SessionLedger(dbFile).Summary();
    Check(snapshot.Count == 1 && snapshot.Total.TotalSeconds == 30 && snapshot.Last == null, "interrupted session");
    ledger.Save("one", "user's profile", 0, 90000, 40000, true);
    ledger.Save("one", "user's profile", 0, 100000, 55000, false);
    ledger.Save("two", "general", 100000, 106000, 6000, true);
    var history = new SessionLedger(dbFile).Summary();
    Check(history.Count == 2 && history.Total.TotalSeconds == 46 && history.Last?.TotalSeconds == 6, "reopen and exclude pause");
}
finally { Directory.Delete(ledgerFolder, true); }
var good = Row(5, 4, 1, 6, 3, 2);
var stable = Row(90, 90, -1, 90, 90, -1);
var uneven = Row(3, 2, 1, 4, -1, -1);
var zero = Row(-1, -1, -1, -1, -1, -1);
Check(good.Median == 3.5 && good.Hits == 6 && good.Stable == 3, "median and hits");
Check(Row(-1, 1, 2, 3, -1, -1).Median == 2, "failed requests excluded");
Check(ProbeScore.Best([zero, uneven, Row(1, 1)]) == null, "no misleading winner");
Check(ProbeScore.Best([uneven, stable]) == stable, "repeatability before latency");
Check(ProbeScore.Best([stable, good]) == good, "success rate first");
Check(System.Text.Json.JsonSerializer.Serialize(zero).Length > 0, "zero-success JSON");

Check(stable.YouTube.Good && stable.Discord.Good, "both main sites pass");
Check(ProbeScore.Best([Row(10,-1,4,20,-1,9)]) == null, "control cannot replace Discord");
Check(ProbeScore.Best([Row(10,1,4,-1,2,9)]) == null, "unstable YouTube excluded");
Check(ProbeScore.Best([Row(10,1,4,-1,2,9), stable]) == stable, "primary services outrank control");
Check(!Row(12).Discord.Failed && !Row(12).YouTube.Good, "pending is not a failure");
Check(zero.Discord.Failed && zero.YouTube.Failed, "both failed");
var diagnostic = Row(-302, -4, 446, -403, -3, -2);
Check(diagnostic.YouTube.RoundOne == "HTTP 302" && diagnostic.YouTube.RoundTwo == "HTTP 403", "HTTP diagnostics");
Check(diagnostic.Discord.RoundOne == "Ошибка TLS" && diagnostic.Discord.RoundTwo == "Ошибка DNS", "connection diagnostics");
Check(diagnostic.Hits == 1 && diagnostic.Median == 446 && diagnostic.Rate == "17%", "control-only success");
var demo = FlowsealReport.Parse(["Config: first.bat (Type: standard)",
    "YouTubeWeb : HTTP:OK TLS1.2:OK TLS1.3:OK | Ping: 10 ms",
    "DiscordMain : HTTP:ERROR TLS1.2:ERROR TLS1.3:ERROR | Ping: 12 ms",
    "Config: second.bat (Type: standard)", "DiscordMain : HTTP:OK TLS1.2:OK TLS1.3:OK | Ping: 8 ms"], "first");
Check(demo.Contains("3/3") && demo.Contains("0/3"), "report isolation and ping ignored");

(HomeViewModel, TestingViewModel) Setup(bool running = false)
{
    if (SessionHost.Active != 0) throw new Exception("Leaked session");
    SessionHost.Starts = SessionHost.FailAt = ProbeService.Calls = 0;
    ProbeService.OnSample = null;
    ProbeService.Net = "mock123";
    ProbeService.Saved = [];
    var install = new InstallationViewModel();
    var home = new HomeViewModel(_ => { }, ReactiveCommand.Create(() => { }), install);
    var test = new TestingViewModel(_ => { }, home);
    install.Load();
    if (running) home.TogglePower.Execute(null);
    return (home, test);
}
void Run(TestingViewModel test, string mode)
{
    test.SetMode.Execute(mode);
    test.Start.Execute(null);
    if (!test.Confirming) throw new Exception("No confirmation");
    test.Accept.Execute(null);
    Check(!test.Running && test.Idle, mode + " returns to idle");
}
var defaults = new AutomationSettings();
Check(!defaults.StartWindows && !defaults.StartSession && !defaults.Keys && defaults.ThemeIcon && defaults.StatusDot,"automation defaults");
Check(defaults.Validate()[0] == (3u,90u),"Ctrl Alt Z");
Check((defaults with { Toggle="" }).Validate()[0] == default,"disabled shortcut");
foreach (var bad in new[] { defaults with { Delay=-1 }, defaults with { Delay=301 }, defaults with { Toggle="Z" },
    defaults with { Restart="alt+CTRL+Z" }, defaults with { Toggle="Alt++" } })
{
    bool refusedKey=false;
    try { bad.Validate(); } catch(ArgumentException) { refusedKey=true; }
    Check(refusedKey,"reject invalid automation");
}
var (timed, _) = Setup(true);
timed.SetStopTimer(15);
Check(timed.TimerActive && !timed.CheckStopTimer(Environment.TickCount64),"timer pending");
timed.SetStopTimer(0);
Check(!timed.TimerActive && !timed.CheckStopTimer(long.MaxValue),"cancel timer");
timed.SetStopTimer(1);
Check(timed.CheckStopTimer(long.MaxValue) && !timed.IsRunning && !timed.TimerActive,"timer stops once");
timed.TogglePower.Execute(null);
timed.SetStopTimer(120);
timed.TogglePower.Execute(null);
Check(!timed.TimerActive && !timed.CheckStopTimer(long.MaxValue),"manual stop clears timer");
var (home, test) = Setup();
test.SetMode.Execute("custom");
Check(!test.CanStart, "empty selection");
test.Choices[1].Marked = true;
Run(test, "custom");
Check(ProbeService.Calls == 6 && test.Results.Single().Name == "second" && home.Configuration == "first", "subset and selection");
Check(SessionHost.Active == 0 && home.Sessions == "0" && home.History.Count == 0 && home.Profiles.Count == 0, "no session pollution");
(home, test) = Setup(true);
Run(test, "quick");
Check(SessionHost.Starts == 1 && home.IsRunning && home.Sessions == "1", "live test without restart");
home.TogglePower.Execute(null);
(home, test) = Setup(true);
Run(test, "full");
Check(home.IsRunning && home.History.Count == 1 && SessionHost.Active == 1 && SessionHost.Starts == 3 && home.Profiles.Count == 1, "restore after full run");
Check(test.Results[0].Name == "second" && !test.CanApply, "fastest result and no automatic switch");
home.TogglePower.Execute(null);
test.ApplyBest.Execute(null);
Check(home.Configuration == "second" && SessionHost.Active == 0, "manual choice");
(home, test) = Setup(true);
ProbeService.OnSample = n => { if (n == 8) test.RequestCancel(); };
Run(test, "full");
Check(home.IsRunning && home.Configuration == "first" && !home.TestingNow && home.Profiles.Count == 1, "restore on cancellation");
Check(test.Results.Any(x => !x.Complete) && ProbeService.Saved.Length == 0 && !test.Recommended, "partial results isolated");
home.TogglePower.Execute(null);
(home, test) = Setup(true);
SessionHost.FailAt = 2;
Run(test, "full");
Check(home.IsRunning && SessionHost.Starts == 3 && !test.Recommended, "declined temporary start");
home.TogglePower.Execute(null);
(home, test) = Setup(true);
SessionHost.FailAt = 3;
Run(test, "full");
Check(!home.IsRunning && home.CanSelect && SessionHost.Active == 0 && home.HasNotice, "declined restoration");
(home, test) = Setup();
home.Installation.External = true;
Check(!test.CanStart, "external process guard");
home.Installation.External = false;
ProbeService.OnSample = _ => ProbeService.Net = "changed";
Run(test, "quick");
Check(!test.HasResults && ProbeService.Saved.Length == 0 && SessionHost.Active == 0, "network changed");
foreach (var version in new[] { "1.10.4", "2.0.0" })
{
    var root = Directory.CreateTempSubdirectory("ZapGuiFilters-").FullName;
    try
    {
        Directory.CreateDirectory(Path.Combine(root, "utils"));
        Directory.CreateDirectory(Path.Combine(root, "lists"));
        var list = Path.Combine(root, "lists", "ipset-all.txt");
        var backup = list + ".backup";
        var game = Path.Combine(root, "utils", "game_filter.enabled");
        var original = "192.0.2.0/24\r\n198.51.100.0/24\r\n";
        File.WriteAllText(list, original);
        var first = new ServiceOptions(root, version);
        Check(first.Values.Game == "disabled" && first.Values.Ip == "loaded", "initial options " + version);
        foreach (var mode in new[] { "disabled", "tcp", "udp", "all" })
        {
            var tcp = mode is "tcp" or "all";
            var udp = mode is "udp" or "all";
            var saved = first.Save(first.Values with { Game = mode, Tcp = tcp ? "1234" : "invalid", Udp = udp ? "4321" : "0" });
            Check(saved.Values.Tcp == (tcp ? "1234" : first.Values.Tcp) &&
                  saved.Values.Udp == (udp ? "4321" : first.Values.Udp) && saved.Values.Game == mode, "active ports " + mode);
            Check(saved.Restore(first).Matches(first), "restore ports " + mode);
        }
        var changed = first.Save(first.Values with { Game = "all", Ip = "none", Updates = true, Tcp = "80,443,2000-3000" });
        Check(changed.Values.Game == "all" && changed.Values.Updates && changed.Values.Ip == "none", "apply settings");
        Check(File.ReadAllText(backup) == original && File.ReadAllText(list).Trim() == "203.0.113.113/32", "ipset preserved");
        var any = changed.Save(changed.Values with { Ip = "any", Game = "udp" });
        Check(new FileInfo(list).Length == 0 && any.Values.Game == "udp", "any state");
        var loaded = any.Save(any.Values with { Ip = "loaded", Game = "tcp" });
        Check(File.ReadAllText(list) == original && loaded.Values.Game == "tcp", "restore list");
        if (version == "2.0.0")
        {
            loaded = loaded.Save(loaded.Values with { Youtube = "disabled" });
            Check(loaded.Values.Youtube == "disabled", "v2 mode");
        }
        var restored = loaded.Restore(first);
        Check(restored.Matches(first) && !File.Exists(game) && !File.Exists(backup), "byte-exact undo");
        File.WriteAllText(game, "mode=tcp");
        var rejected = false;
        try { restored.Save(restored.Values with { Updates = true }); }
        catch (IOException) { rejected = true; }
        Check(rejected && File.ReadAllText(game) == "mode=tcp", "reject stale edits");
        File.WriteAllText(list, "");
        var noList = new ServiceOptions(root, version);
        var blocked = false;
        try { noList.Save(noList.Values with { Ip = "loaded" }); }
        catch (InvalidDataException) { blocked = true; }
        Check(blocked && new FileInfo(list).Length == 0, "no missing backup overwrite");
    }
    finally { Directory.Delete(root, true); }
}
foreach (var invalid in new[] { "0", "80-40", "65536", "1,,3", "80&echo", "-1" })
{
    var rejected = false;
    try { ServiceOptions.Range(invalid); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "invalid ports " + invalid);
}
var chartHome = Setup().Item1;
var report = new StatisticsViewModel(_ => { },chartHome);
report.Refresh();
Check(report.Empty && report.Bars.Length==7 && report.Cells.Count==371 && report.Slices.Length==0,"empty dashboard");
var localDate = DateOnly.FromDateTime(DateTime.Now);
for (var index=0; index<13; index++)
    chartHome.History.Add(new SessionRow(index.ToString(), "config"+index, 0, 1000, 1000, true, new() { [localDate] = 1000 }));
report.Refresh();
Check(report.Today=="13 с" && report.Streak=="1" && report.Launches=="13","current totals");
Check(report.Slices.Length==6 && Math.Abs(report.Slices.Sum(x=>x.Share)-1)<0.00001,"donut distribution");
Check(report.Rows.Length==10 && report.CanNext,"first page");
report.Next.Execute(null);
Check(report.Rows.Length==3 && report.CanBack && !report.CanNext,"last page");
report.Search="CONFIG12";
Check(report.Rows.Length==1 && !report.CanBack,"search resets page");
report.Period.Execute("month");
Check(report.Bars.Length==30 && report.Bars[^1].Size==116,"30 day chart");
report.Period.Execute("year");
Check(report.Bars.Length==12 && report.Bars[^1].Size==116,"12 month chart");
var managed = Setup(true).Item1;
Check(managed.History.Count==1 && managed.LiveId!=null,"managed tracking");
managed.CloseLedger();
Check(managed.History.Single().Done && managed.LiveId==null,"close saves final checkpoint");
managed.TogglePower.Execute(null);
foreach (var offset in new[] { -12, 3, 14 })
{
    var zone = TimeZoneInfo.CreateCustomTimeZone("test",TimeSpan.FromHours(offset),"test","test");
    var start2027 = new DateTimeOffset(2027,1,1,0,0,0,zone.BaseUtcOffset).ToUniversalTime();
    Check(!WinterEvent.Eligible(start2027.AddTicks(-1),zone) && WinterEvent.Eligible(start2027,zone)
        && WinterEvent.Eligible(start2027.AddHours(12).AddTicks(-1),zone)
        && !WinterEvent.Eligible(start2027.AddHours(12),zone)
        && !WinterEvent.Eligible(start2027.AddYears(1),zone),"New Year boundaries " + offset);
}
{
    var holidayStore = new SessionLedger(":memory:");
    holidayStore.ReadIdentity();
    var midnight = new DateTimeOffset(new DateTime(2027,1,1,0,0,0,DateTimeKind.Local));
    Check(holidayStore.Award([],false,midnight).Bonus==0,"hidden in tray");
    var festive = holidayStore.Award([],false,midnight,true);
    Check(festive.Bonus==2027 && festive.Added.Single()==WinterEvent.Id,"winter XP");
    Check(holidayStore.Award([],false,midnight.AddHours(1),true).Added.Length==0,"winter once");
    Check(holidayStore.Award([],false,midnight.AddDays(1),true).Bonus==2027,"winter persists");
}
var awardDir = Directory.CreateTempSubdirectory("ZapGuiAwards-").FullName;
try
{
    var location = Path.Combine(awardDir,"profile.db");
    var store = new SessionLedger(location);
    var now = new DateTimeOffset(new DateTime(2026, 6, 8, 12, 35, 0, DateTimeKind.Local));
    var active = DateOnly.FromDateTime(now.LocalDateTime);
    var initial = store.ReadIdentity();
    Check(store.ReadLook(2) == new Look(2), "existing accent migration");
    foreach (var old in new[] { (3,2), (5,3), (6,5) })
        Check(Look.Decode("{\"Tone\":" + old.Item1 + "}")?.Tone == old.Item2, "legacy palette " + old.Item1);
    for (int tone=0;tone<9;tone++)
    {
        var sample = new Look(tone,1,1,1,false,true);
        store.SaveLook(sample);
        Check(new SessionLedger(location).ReadLook(0) == sample,"theme round trip " + tone);
    }
    var savedLook = new Look(4,2,1,2,false,false);
    store.SaveLook(savedLook);
    Check(new SessionLedger(location).ReadLook(0) == savedLook, "appearance after restart");
    store.SaveLook(new Look());
    Check(store.ReadLook(4).Snow == null && store.ReadLook(4).Tone == 0,"season reset");
    Check(initial.Name=="Void" && initial.Visible,"default identity");
    Check(initial.Trim=="" && initial.Pin=="","plain identity by default");
    var styled=initial with { Trim="spark",Pin="moon" };
    store.SaveIdentity(styled);
    Check(new SessionLedger(location).ReadIdentity()==styled,"profile cosmetics survive restart");
    store.SaveIdentity(new Identity("D'Art","✦","",false));
    var fixture = new List<SessionRow>();
    Check(store.Award(fixture,false,now).Total==0,"no sample XP");
    fixture.Add(new SessionRow("a","general",now.ToUnixTimeMilliseconds(),now.ToUnixTimeMilliseconds(),3600000,true,new() { [active]=3600000 }));
    var firstGrant=store.Award(fixture,false,now);
    Check(firstGrant.Total==60 && firstGrant.Added.Length==2,"history backfill");
    var reopened = new SessionLedger(location);
    Check(reopened.ReadIdentity().Name=="D'Art" && !reopened.ReadIdentity().Visible,"persist identity");
    var repeatGrant=reopened.Award(fixture,false,now);
    Check(repeatGrant.Total==60 && repeatGrant.Added.Length==0,"idempotent XP");
    var passed=reopened.Award(fixture,true,now);
    Check(passed.Total==160 && passed.Level==2 && passed.Progress==60,"test award and level");
    Check(store.Award(fixture,false,now).Total==160,"test reward persists");
    Check(AwardState.LevelFor(99)==1 && AwardState.LevelFor(100)==2 && AwardState.LevelFor(210)==3,"level boundaries");
    Check(AwardState.LevelFor(58410)==100,"SS threshold");
    for (var n=1;n<7;n++) fixture.Add(new SessionRow("b"+n,"config"+n,now.ToUnixTimeMilliseconds(),now.ToUnixTimeMilliseconds(),1000,true,new() { [active.AddDays(-n)]=1000 }));
    var extra = store.Award(fixture,false,now);
    Check(extra.Won.ContainsKey("days7") && extra.Won.ContainsKey("configs"),"chain and configurations");
    Check(extra.Goals.Length==33 && extra.Goals.Count(x=>x.Secret)==7,"collection size");
    Check(extra.Goals.Select(g=>g.Id).Distinct().Count()==33,"unique reward keys");
    SessionRow Sample(int offset,int h,int m,int minutes,string config="Main")
    {
        var local = new DateTimeOffset(new DateTime(2026,6,8,h,m,0,DateTimeKind.Local).AddDays(offset));
        var startMs = local.ToUnixTimeMilliseconds();
        var ms = minutes * 60_000L;
        var parts = new Dictionary<DateOnly,long>();
        ActivityDays.Add(parts,startMs+ms,ms);
        return new SessionRow(Guid.NewGuid().ToString(),config,startMs,startMs+ms,ms,true,parts);
    }
    bool Unlocked(string id,params SessionRow[] sessions)
    {
        var goal = AwardState.Evaluate(sessions.ToList(),false,new DateOnly(2026,12,31)).Single(g=>g.Id==id);
        return goal.Value>=goal.Target;
    }
    Check(!Unlocked("mirror",Sample(0,11,11,9)) && Unlocked("mirror",Sample(0,11,11,10)),"mirror duration");
    Check(Unlocked("lucky13",Sample(-87,12,35,10)) && !Unlocked("lucky13",Sample(5,12,35,10)),"Friday 13 March");
    Check(!Unlocked("owl",Sample(0,1,30,59)) && Unlocked("owl",Sample(0,1,30,60)) && !Unlocked("owl",Sample(0,5,0,60)),"night window");
    Check(!Unlocked("tour",Sample(0,10,0,10),Sample(0,11,0,10,"main"),Sample(0,12,0,10,"Alt")),"configuration case");
    Check(Unlocked("tour",Sample(0,10,0,10),Sample(0,11,0,10,"ALT1"),Sample(0,12,0,10,"ALT2")),"three configurations");
    Check(!Unlocked("morning",Sample(0,5,0,10),Sample(0,6,0,10),Sample(1,8,59,10)),"unique dates");
    Check(Unlocked("morning",Sample(0,5,0,10),Sample(1,6,0,10),Sample(2,8,59,10)),"morning window");
    var weekRows = Enumerable.Range(0,7).Select(i=>Sample(i,13,0,30)).ToArray();
    Check(Unlocked("weekday_set",weekRows) && Unlocked("workweek",weekRows),"all weekdays");
    Check(!Unlocked("workweek",weekRows.Take(4).Append(Sample(11,13,0,30)).ToArray()),"separate weeks");
    Check(Unlocked("weekends",new[]{5,6,12,13,19,20}.Select(i=>Sample(i,13,0,30)).ToArray()),"three weekends");
    Check(Unlocked("seasons",new[]{0,95,185,-90}.Select(i=>Sample(i,13,0,30)).ToArray()),"four seasons");
    var busyMonth = Enumerable.Range(0,20).Select(i=>Sample(i,12,35,180)).ToList();
    var grant = store.Award(busyMonth,false,now.AddDays(21));
    Check(new[]{"month_grid","anchor","ten_runs","long_runs","clockwork"}.All(grant.Won.ContainsKey),"monthly awards");
    var repeated = store.Award(busyMonth,false,now.AddDays(21));
    Check(repeated.Added.Length==0 && repeated.Total==grant.Total,"retroactive awards only once");
    Check(Unlocked("trio",Sample(0,8,0,60),Sample(1,8,0,60,"ALT1"),Sample(2,8,0,60,"ALT2")),"three hours by profile");
    Check(Unlocked("evening",Enumerable.Range(0,5).Select(i=>Sample(i,18,0,10)).ToArray()),"five evenings");
}
finally { Directory.Delete(awardDir,true); }
var (awardHome,awardTest)=Setup();
var collection = new AchievementsViewModel(_=>{});
collection.Attach(awardHome);
Run(awardTest,"quick");
Check(collection.Items.All(m=>!m.Earned),"quick does not earn full test");
Run(awardTest,"full");
collection.Filter.Execute("won");
Check(collection.Items.Length==1 && collection.Items[0].Name=="Испытатель","full test earns only test reward");
collection.Filter.Execute("secrets");
Check(collection.Items.Length==7 && collection.Items.All(m=>m.Secret && !m.Earned),"secret filter");
collection.Filter.Execute("won");
collection.Edit.Execute(null);
collection.DraftName=" ";
collection.Save.Execute(null);
Check(collection.Editing && collection.HasMessage,"empty name declined");
collection.DraftName="Tester";
collection.DraftVisible=false;
collection.Save.Execute(null);
Check(!collection.Visible && collection.Name=="Tester" && collection.Avatar=="T","profile update");
Check(ReleaseFeed.Repo(" dev/ZapGui ")=="dev/ZapGui","repository format");
foreach (var badRepo in new[]{"https://example.com/a","../dev","user/a?b","repo"})
{
    var blockedRepo=false;
    try { ReleaseFeed.Repo(badRepo); } catch(InvalidDataException) { blockedRepo=true; }
    Check(blockedRepo,"reject invalid repository");
}
var badDigest=false;
try { ReleaseFeed.Verify([1,2,3]); } catch(InvalidDataException) { badDigest=true; }
Check(badDigest,"reject incorrect SHA-256");
var unpack=Directory.CreateTempSubdirectory("ZapGuiZip-").FullName;
try
{
    foreach (var item in new[]{"../outside.txt","/absolute.txt","C:/file","safe/../file","dir/file:stream","CON.txt","folder/file.txt"})
    {
        using var buffer = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(buffer,System.IO.Compression.ZipArchiveMode.Create,true))
        {
            using var entry=zip.CreateEntry(item).Open();
            entry.WriteByte(42);
        }
        var accepted=true;
        try { ReleaseFeed.Extract(buffer.ToArray(),unpack,CancellationToken.None); }
        catch(InvalidDataException) { accepted=false; }
        Check(accepted==(item=="folder/file.txt"),"zip path "+item);
    }
    Check(File.ReadAllBytes(Path.Combine(unpack,"folder","file.txt")).Single()==42,"zip content");
}
finally { Directory.Delete(unpack,true); }
var latestLink = "https://github.com/"+ReleaseFeed.Source+"/releases/tag/";
var fallbackRelease=ReleaseFeed.FromRedirect(ReleaseFeed.Source,new Uri(latestLink+"2.0.0"));
Check(fallbackRelease.Version=="2.0.0" && fallbackRelease.Download?.EndsWith("2.0.0.zip")==true,"release fallback");
Check(ReleaseFeed.FromRedirect(ReleaseFeed.Source,new Uri(latestLink+"2.1.0")).Download==null,"no unverified update");
foreach(var wrongLink in new[]{latestLink+"2.0.0-beta",latestLink.Replace("github.com","example.org")+"2.0.0",latestLink.Replace("https:","http:")+"2.0.0",latestLink.Replace("Flowseal","other")+"2.0.0"})
{
    var refused=false;
    try { ReleaseFeed.FromRedirect(ReleaseFeed.Source,new Uri(wrongLink)); }
    catch(InvalidDataException) { refused=true; }
    Check(refused,"reject foreign or invalid release redirect");
}
Console.WriteLine($"PASS {count} checks");
