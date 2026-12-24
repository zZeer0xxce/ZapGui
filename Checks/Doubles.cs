using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using ReactiveUI;

namespace Avalonia.Threading
{
    public sealed class DispatcherTimer
    {
        public TimeSpan Interval { get; set; }
        public event EventHandler Tick { add { } remove { } }
        public void Start() { }
        public void Stop() { }
    }
}

namespace ReactiveUI
{
    public abstract class ReactiveObject
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public void RaisePropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        public void RaiseAndSetIfChanged<T>(ref T field, T value, [CallerMemberName] string name = "")
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            RaisePropertyChanged(name);
        }
    }
    public sealed class FakeCommand(Func<object?, Task> run) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? value) => true;
        public void Execute(object? value) => run(value).GetAwaiter().GetResult();
    }
    public static class ReactiveCommand
    {
        public static ICommand Create(Action a) => new FakeCommand(_ => { a(); return Task.CompletedTask; });
        public static ICommand Create<T>(Action<T> a) => new FakeCommand(x => { a((T)x!); return Task.CompletedTask; });
        public static ICommand CreateFromTask(Func<Task> a) => new FakeCommand(_ => a());
    }
}

namespace ZapGui.Desktop.ViewModels
{
    public class ViewModelBase : ReactiveObject { }
    public class SectionViewModel : ViewModelBase
    {
        public bool IsActive { get; set; }
        public ICommand Open { get; } = ReactiveCommand.Create(() => { });
        internal SectionViewModel(string name, string summary, Action<SectionViewModel> go) { }
    }
    public sealed class ToastViewModel
    {
        public void Show(string a, string b, bool warning = false, bool success = false) { }
        public void Hide() { }
    }
    public sealed class InstallationViewModel
    {
        public event Action? Updated;
        public event Action ModeChanged { add { } remove { } }
        public string[] Names { get; } = ["first", "second"];
        public string Catalog => "fake";
        public bool Connected => true;
        public bool EngineFree => !External && Services.SessionHost.Active == 0;
        public bool CanEdit { get; private set; } = true;
        public string Folder => "fixture";
        public string Summary => "fixture";
        public bool ObservationOnly => External;
        public bool External { get; set; }
        public ICommand Open { get; } = ReactiveCommand.Create(() => { });
        internal void SetLocked(bool locked) => CanEdit = !locked;
        public void Load() => Updated?.Invoke();
    }
}

namespace ZapGui.Desktop.Services
{
    internal static class ConfigurationHistory
    {
        public static string Restore(string build, out bool failed) { failed = false; return "first"; }
        public static bool Save(string build, string name) => true;
    }
    internal sealed class ConfigurationProfiles
    {
        public int Count;
        public bool Record(string name) { Count++; return true; }
        public bool Load(string build) => true;
        public string Label(string name) => name;
    }
    internal sealed class SessionHost : IDisposable
    {
        public static int Active, Starts, FailAt;
        public bool Ended { get; private set; } = true;
        public Task StartAsync(string folder, string name)
        {
            if (Active != 0) throw new Exception("Overlapping hosts");
            if (++Starts == FailAt) throw new InvalidOperationException("Запуск отменён.");
            Active++;
            Ended = false;
            return Task.CompletedTask;
        }
        public Task StopAsync() { Dispose(); return Task.CompletedTask; }
        public void Dispose() { if (!Ended) Active--; Ended = true; }
    }
    internal static class ProbeService
    {
        public static string[] Hosts = ["a", "b", "c"];
        public static string Net = "mock123";
        public static int Calls;
        public static Action<int>? OnSample;
        public static ProbeScore[] Saved = [];
        public static string Key(string build, string profile) => build + profile;
        public static string Network() => Net;
        public static ProbeScore[] Load(string key) => [];
        public static void Save(string key, ProbeScore[] rows) => Saved = rows;
        public static Task<int> Measure(string host, CancellationToken token)
        {
            Calls++;
            OnSample?.Invoke(Calls);
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Calls <= 6 ? 150 : 90);
        }
    }
}
