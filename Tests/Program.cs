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
