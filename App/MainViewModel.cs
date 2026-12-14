using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Diagnostics;

class Command(Func<Task> action) : ICommand
{
    public bool CanExecute(object? p) => true;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public async void Execute(object? p) => await action();
}
class MainViewModel
{
    readonly Disk files = new();
    readonly Games games = new();
    readonly Engine engine;
    public MainViewModel() { engine = new(new Settings(), new Plans(), games, files); }
    public bool Active { get; private set; }
    public bool Busy { get; private set; }
    public string Location { get; private set; } = "";
    public string SystemInfo { get; private set; } = "Reading hardware…";
    public string[] Status = new string[8];
    public ObservableCollection<string> Log { get; } = [];
    public event Action? Changed;
    public static readonly string[] Titles = ["", "High Performance", "Game Mode", "High-performance GPU", "Disable fullscreen optimizations", "Background recording off", "Clean temporary files", "Boost Fortnite"];
    public void Report(string action, string result, string state = "Success")
    {
        Log.Insert(0, $"{DateTime.Now:HH:mm:ss}    {state}    ·    {action}    {result}");
        if (Log.Count > 250) Log.RemoveAt(250);
    }
    public async Task Guard(string title, Func<Task> work)
    {
        try { await work(); }
        catch (Skip e) { Report(title, e.Message, "Skipped"); }
        catch (Exception e) { Report(title, e is System.ComponentModel.Win32Exception { NativeErrorCode: 5 } ? "Windows denied access. No workaround attempted." : e.Message, "Failed"); }
    }
    public async Task Work(Func<Task> action)
    {
        if (Busy) { Report("Busy", "Please wait", "Skipped"); return; }
        Busy = true; Changed?.Invoke();
        try { await Guard("Tweaks", action); }
        finally { Busy = false; Changed?.Invoke(); }
    }
    public Task Activate(string? key) => Work(async () =>
    {
#if DEBUG && STANDALONE_PLAYTEST
        Active = true;
        Report("Playtest", "Local testing only. Changes persist until you undo them.");
#else
        await Guard("License", async () =>
        {
            var result = await Task.Run(() => new License(files).Check(key));
            Active = true; Report("License", result);
        });
#endif
        if (key == null)
        {
            await Guard("Detection", async () =>
            {
                Location = await Task.Run(() => Detection.Find(files));
                Report("Fortnite", Location == "" ? "Not found. Use Browse." : Location, Location == "" ? "Skipped" : "Success");
            });
            await Refresh();
        }
    });
    public Task Browse(string path) => Work(async () =>
    {
        if (!Detection.Valid(files, path)) throw new IOException("Choose " + Detection.Exe);
        files.Save("path.txt", path); Location = path; Report("Browse", path);
        await Refresh();
    });
    public async Task Refresh()
    {
        await Task.Run(() =>
        {
            SystemInfo = Hardware.Info(Location);
            for (int i = 1; i <= 7; i++) try { Status[i] = engine.Status(i, Location); } catch { Status[i] = "Unknown"; }
        });
    }
    public Task Apply(int id, bool undo, bool confirm) => Work(async () =>
    {
        if (!undo && !Active) throw new Skip("Activate first.");
        foreach (int i in id == 0 ? Enumerable.Range(1, 7) : [id])
        {
            var name = Titles[i];
            await Guard(name, async () => Report(name, await Task.Run(() => engine.Run(i, Location, undo, confirm))));
        }
        await Refresh();
    });
    public string PriorityStatus()
    {
        try { return engine.Status(7, Location); }
        catch { return "Unknown"; }
    }
    public bool Running() => games.Running();
    public void Discord()
    {
        if (!Uri.TryCreate(AppConfig.DiscordInviteUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https") throw new IOException("Invite not configured. Contact MK.");
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); Report("Discord", "Sent link to browser");
    }
}
