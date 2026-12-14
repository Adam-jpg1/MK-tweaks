using System.Text.Json;
static void Assert(bool pass, string message)
{
    if (!pass) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static void Throws<T>(Action run, string name) where T : Exception
{
    try { run(); } catch (T) { Assert(true, name); return; }
    throw new Exception(name);
}
var f = new Fake();
var engine = new Engine(f, f, f, f);
var path = Detection.Find(f);
Assert(path == Fake.PathName, "manifest after malformed file");
var plan = f.Plan;
var original = new Raw(3, [9, 0, 4]);
f.Values["AllowAutoGameMode"] = original;
f.Values[path] = Raw.Str("~ RUNASADMIN");
foreach (int i in new[] { 1, 2, 4, 5, 7, 3 })
{
    engine.Run(i, path, false);
    engine.Run(i, path, false);
    Assert(engine.Status(i, path) is "On" or "High" or "Active", "apply twice " + i);
    if (i == 4) Assert(f.Values[path].Text == "~ RUNASADMIN DISABLEDXMAXIMIZEDWINDOWEDMODE", "preserve flags");
    engine.Run(i, path, true);
    Assert(f.Plan == plan && f.Copy == null && f.Priority == 32 && f.Values.Count == 2 &&
        f.Values["AllowAutoGameMode"].Type == 3 && f.Values["AllowAutoGameMode"].Data.SequenceEqual(original.Data) &&
        f.Values[path].Text == "~ RUNASADMIN", "restore exact and absent values " + i);
}
f.Fail = true;
Throws<IOException>(() => engine.Run(2, path, false), "backup failure");
Assert(!f.Values.ContainsKey("AutoGameModeEnabled"), "no write without backup");
Throws<IOException>(() => engine.Run(6, path, false, true), "backup failure blocks cleanup");
Assert(f.Removed == 0, "no deletions on failed backup");
f.Fail = false;
Throws<Skip>(() => engine.Run(3, "", false), "missing executable");
f.Missing = true;
Throws<Skip>(() => engine.Run(7, path, false), "game closed");
f.Missing = false;
engine.Run(7, path, false);
f.Start++;
f.Priority = 64;
engine.Run(7, path, true);
Assert(f.Priority == 64, "PID reuse does not change new process");
engine.Run(2, path, false);
f.Deny = true;
Throws<UnauthorizedAccessException>(() => engine.Run(2, path, true), "failed restore");
f.Deny = false;
engine.Run(2, path, true);
Assert(f.Values.Count == 2, "retry restore");
Throws<Skip>(() => engine.Run(6, path, false), "confirmation required");
Assert(engine.Run(6, path, false, true).Contains("2 skipped") && f.Removed == 1, "locked and junction skipped");
Throws<Skip>(() => engine.Run(6, path, true), "cleanup cannot undo");
f.Docs["backup.json"] = "broken";
Throws<IOException>(() => engine.Run(1, path, false), "corruption blocks changes");
Assert(f.Docs.Count(x => x.Value == "broken") == 2, "damaged file retained and copied");
var vector = JsonSerializer.Deserialize<Vector>(Convert.FromBase64String(args.Single()))!;
var t = vector.token;
Assert(t.Verify(vector.pub, vector.owner) == vector.id, "WebCrypto to .NET P1363");
var bytes = Convert.FromBase64String(t.payload);
bytes[2] ^= 1;
Throws<InvalidDataException>(() => (t with { payload = Convert.ToBase64String(bytes) }).Verify(vector.pub, vector.owner), "tamper");
Throws<InvalidDataException>(() => t.Verify(vector.pub, "wrong"), "wrong machine");

// Synthetic traces, no process or display APIs are used by these tests.
string[] Csv(int count = 3000) => new[] { "Application,ProcessID,SwapChainAddress,MsBetweenPresents", "x,7,0xA,0", "x,7,0xB,250", "other,99,0xA,500" }
    .Concat(Enumerable.Repeat("x,7,0xA,10", count)).ToArray();
var sample = Csv();
var baseline = Frames.Read(sample, 7);
Assert(baseline.Count == 3000 && baseline.Average == 100 && baseline.Low == 100 && baseline.Spikes == 0, "dominant swap chain and PID only");
sample[^1] = "x,7,0xA,100";
var slow = Frames.Read(sample, 7);
Assert(slow.Average < 100 && Math.Abs(slow.Low - 1000d / 13) < .001 && slow.Spikes == 1 && slow.Worst == 100, "slowest one percent and spike");
Assert(slow.Compare(baseline).Contains("Spikes +1"), "signed run differences");
sample[^1] = "x,7,0xA,NaN";
Throws<InvalidDataException>(() => Frames.Read(sample, 7), "reject nonfinite timing");
Throws<InvalidDataException>(() => Frames.Read(["bad header"], 7), "missing PresentMon metric");
Throws<InvalidDataException>(() => Frames.Read(Csv(100), 7), "incomplete trace");
Throws<InvalidDataException>(() => Frames.Read(Csv(), 88), "missing requested PID");
var stub = new FakeRecorder(baseline);
var pair = new Comparison(stub);
void Record(bool after) => pair.Run(after, new Progress<string>(), default).GetAwaiter().GetResult();
Throws<Skip>(() => Record(true), "baseline required");
Record(false); stub.Result = slow; Record(true);
Assert(pair.Before == baseline && pair.After == slow, "retain both runs");
stub.Result = null;
Throws<IOException>(() => Record(false), "recording failure");
Assert(pair.Before == baseline && pair.After == slow, "failed run preserves comparison");
stub.Result = baseline; Record(false);
Assert(pair.After == null, "new baseline clears previous after");

var panel = new FakeScreen();
var store = new Fake();
var displayEngine = new Engine(store, store, store, store, panel);
Throws<Skip>(() => displayEngine.Run(8, path, false), "refresh must be chosen explicitly");
store.Fail = true;
Throws<IOException>(() => displayEngine.Run(8, path, false, true), "display backup failure");
Assert(panel.Current.Hz == 60, "no display change before backup");
store.Fail = false;
displayEngine.Run(8, path, false, true);
Assert(panel.Current.Hz == 144, "supported rate applied");
Throws<Skip>(() => displayEngine.Run(8, path, false, true), "display double apply preserves original");
panel.Current = panel.Current with { Identity = "other" };
Throws<Skip>(() => displayEngine.Run(8, path, true), "reject different display");
panel.Current = panel.Current with { Identity = "primary" };
new Engine(store, store, store, store, panel).Run(8, path, true);
Assert(panel.Current.Hz == 60, "restore display after reopening app");
var day = new DateOnly(2026, 12, 13);
var scan = new ScanData("Sample CPU", 4, 8192, 900, "No (seek penalty)",
    [new("NVIDIA GeForce", "v1", day.AddDays(-210)), new("Intel", "v2", day)], panel.Inspect(),
    [new("light", 1, 22), new("busy", 15, 30), new("large", 1, 1300)]);
var advice = Recommendations.For(scan, day).ToArray();
Assert(advice.Any(a => a.Tweak == 8) && advice.Any(a => a.Tweak == 3), "refresh and hybrid GPU suggestions");
Assert(advice.Count(a => a.Detail.Contains("six months")) == 1 && advice.Count(a => a.Link != null) == 2, "dated driver review with vendor links");
Assert(advice.Any(a => a.Detail.Contains("busy") && a.Detail.Contains("large") && !a.Detail.Contains("light")), "background app thresholds");
Assert(advice.Any(a => a.Detail.Contains("16 GB")) && advice.Any(a => a.Detail.Contains("NVMe storage")), "RAM and drive advice");
var unknown = Recommendations.For(scan with { Display = null, Cards = [], Load = null, Storage = null }, day).ToArray();
Assert(!unknown.Any(a => a.Tweak is 8 or 3 || a.Link != null), "no hardware guesses when unavailable");
Assert(!Recommendations.For(scan with { Display = new(panel.Current, 60) }, day).Any(a => a.Tweak == 8), "skip display at maximum");

var offers = Recommendations.For(scan with { Offers = ["Display test driver"] }, day);
Assert(offers.Any(a => a.Detail.Contains("Display test driver")), "report pending display driver without installing");
var emptyOffer = Recommendations.For(scan with { Offers = [] }, day);
Assert(emptyOffer.Any(a => a.Detail.Contains("does not prove the driver is current")), "empty offline catalog is inconclusive");
record Vector(Token token, string owner, string id, string pub);
class Fake : IRegs, IFiles, IPower, IGames
{
    static readonly string Root = OperatingSystem.IsWindows() ? @"C:\Epic" : "/Epic";
    public static string PathName => Path.Combine(Root, "FortniteGame", "Binaries", "Win64", Detection.Exe);
    public Dictionary<string, string> Docs = new() { ["bad"] = "{", ["item"] = JsonSerializer.Serialize(new { AppName = "Fortnite", InstallLocation = Root }) };
    public Dictionary<string, Raw> Values = new();
    public Guid Plan = Guid.NewGuid();
    public Guid? Copy;
    public int Priority = 32, Removed;
    public bool Fail, Deny, Missing;
    public long Start = 111;
    public string? Read(string n) => Docs.GetValueOrDefault(n);
    public void Save(string n, string text) { if (Fail) throw new IOException(); Docs[n] = text; }
    public IEnumerable<string> Items() => ["bad", "item"];
    public bool Exists(string p) => p == PathName;
    public IEnumerable<string> TempFiles() => ["file", "locked", "junction"];
    public bool IsLink(string p) => p == "junction";
    public long Remove(string p)
    {
        if (p == "locked") throw new IOException();
        if (p != "file") throw new Exception();
        Removed++; return 1024;
    }
    public Raw? Read(string p, string n) => Values.GetValueOrDefault(n);
    public void Write(string p, string n, Raw? v)
    {
        if (Deny) throw new UnauthorizedAccessException();
        if (v == null) Values.Remove(n); else Values[n] = v;
    }
    public Guid Active() => Plan;
    public bool Available(Guid id) => Copy == id;
    public void Duplicate(Guid from, Guid to) => Copy = to;
    public void Set(Guid id) => Plan = id;
    public void Delete(Guid id) => Copy = null;
    public Game? Current() => Missing ? null : new(45, Start, Priority);
    public void Set(Game g, int priority) => Priority = priority;
}
class FakeScreen : IDisplay
{
    public ScreenMode Current = new("primary", 1920, 1080, 32, 0, 60);
    public DisplayInfo Inspect() => new(Current, 144);
    public void Set(ScreenMode value)
    {
        if (!Current.SameScreen(value)) throw new Skip("screen changed");
        Current = value;
    }
}
class FakeRecorder(Frames result) : IBenchmark
{
    public Frames? Result = result;
    public Task<Frames> Record(IProgress<string> progress, CancellationToken cancel) => Task.FromResult(Result ?? throw new IOException());
}
