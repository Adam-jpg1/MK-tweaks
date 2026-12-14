using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

public record Raw(uint Type, byte[] Data)
{
    public static Raw Str(string s) => new(1, Encoding.Unicode.GetBytes(s + "\0"));
    public static Raw Dword(int n) => new(4, BitConverter.GetBytes(n));
    [System.Text.Json.Serialization.JsonIgnore]
    public string Text => Type == 1 ? Encoding.Unicode.GetString(Data).TrimEnd('\0') : throw new IOException("Unexpected registry type. Left unchanged.");
}
public record Game(int Id, long Started, int Priority);
public interface IRegs
{
    Raw? Read(string path, string name);
    void Write(string path, string name, Raw? value);
}
public interface IPower
{
    Guid Active();
    bool Available(Guid id);
    void Duplicate(Guid from, Guid to);
    void Set(Guid id);
    void Delete(Guid id);
}
public interface IGames
{
    Game? Current();
    void Set(Game identity, int priority);
}
public interface IFiles
{
    string? Read(string name);
    void Save(string name, string text);
    bool Exists(string path);
    IEnumerable<string> Items();
    IEnumerable<string> TempFiles();
    bool IsLink(string path);
    long Remove(string file);
}
public static class Detection
{
    public const string Exe = "FortniteClient-Win64-Shipping.exe";
    public static bool Valid(IFiles f, string path) => Path.IsPathFullyQualified(path) &&
        string.Equals(Path.GetFileName(path), Exe, StringComparison.OrdinalIgnoreCase) && f.Exists(path);
    public static string Find(IFiles f)
    {
        foreach (var item in f.Items())
        {
            try
            {
                using var doc = JsonDocument.Parse(f.Read(item) ?? "");
                var root = doc.RootElement;
                if (root.GetProperty("AppName").GetString() != "Fortnite") continue;
                var path = Path.Combine(root.GetProperty("InstallLocation").GetString()!, "FortniteGame", "Binaries", "Win64", Exe);
                if (Valid(f, path)) return path;
            }
            catch (Exception e) when (e is JsonException or IOException or ArgumentException or InvalidOperationException or KeyNotFoundException or UnauthorizedAccessException) { }
        }
        var last = f.Read("path.txt") ?? "";
        return Valid(f, last) ? last : "";
    }
}
public record Original(string Path, Raw?[] Values, Guid? Plan = null, Guid? Copy = null, Game? Process = null, ScreenMode? Screen = null);
public record Archive(string Payload, string Digest);
public class Skip(string reason) : Exception(reason);
public class Engine(IRegs reg, IPower power, IGames games, IFiles files, IDisplay? display = null)
{
    const string Backup = "backup.json";
    static readonly Guid High = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    const string Bar = @"Software\Microsoft\GameBar", Flag = "DISABLEDXMAXIMIZEDWINDOWEDMODE";
    static (string Key, string Name, Raw? Desired)[] Targets(int id, string path) => id switch
    {
        2 => [(Bar, "AutoGameModeEnabled", Raw.Dword(1)), (Bar, "AllowAutoGameMode", Raw.Dword(1))],
        3 => [(@"Software\Microsoft\DirectX\UserGpuPreferences", path, Raw.Str("GpuPreference=2;"))],
        4 => [(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", path, null)],
        5 => [(@"System\GameConfigStore", "GameDVR_Enabled", Raw.Dword(0)), (@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", Raw.Dword(0))],
        _ => []
    };
    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    Dictionary<int, Original> Load()
    {
        var data = files.Read(Backup);
        if (data == null) return new();
        try
        {
            var a = JsonSerializer.Deserialize<Archive>(data)!;
            if (Hash(a.Payload) != a.Digest) throw new InvalidDataException();
            var entries = JsonSerializer.Deserialize<Dictionary<int, Original>>(a.Payload)!;
            foreach (var (id, o) in entries)
                if (id is < 1 or 6 or > 8 || o.Values.Length != Targets(id, o.Path).Length ||
                    id == 8 && o.Screen == null || id == 1 && o.Plan == null || id == 7 && o.Process == null ||
                    id is 3 or 4 && !Path.IsPathFullyQualified(o.Path)) throw new InvalidDataException();
            return entries;
        }
        catch
        {
            var name = "damaged-" + Hash(data) + ".json";
            if (files.Read(name) == null) files.Save(name, data);
            throw new IOException("Backup damaged. Original and copy kept. Restore a known good backup.json.");
        }
    }
    void Save(Dictionary<int, Original> entries)
    {
        var s = JsonSerializer.Serialize(entries);
        files.Save(Backup, JsonSerializer.Serialize(new Archive(s, Hash(s))));
    }
    static Raw Layers(Raw? old)
    {
        var flags = (old?.Text ?? "").Trim().TrimStart('~').Trim();
        if (!flags.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(Flag, StringComparer.OrdinalIgnoreCase))
            flags = (flags + " " + Flag).Trim();
        return Raw.Str("~ " + flags);
    }
    public string Status(int id, string path)
    {
        if (id == 6) return "Permanent";
        var o = Load().GetValueOrDefault(id);
        if (id is 3 or 4 && !Detection.Valid(files, path)) return o == null ? "Browse first" : "Undo available";
        if (id == 8) return display!.Inspect().Current.Hz + " Hz";
        if (id == 1) return power.Active() == (o?.Copy ?? High) ? "Active" : "Inactive";
        if (id == 7) return games.Current()?.Priority switch { null => "Not running", 128 => "High", _ => "Normal or custom" };
        foreach (var t in Targets(id, path))
        {
            var v = reg.Read(t.Key, t.Name);
            if (v == null) return "Off";
            var want = t.Desired ?? Layers(v);
            if (v.Type != want.Type || !v.Data.SequenceEqual(want.Data)) return "Off";
        }
        return "On";
    }
    public string Run(int id, string path, bool undo, bool confirmed = false)
    {
        if (id == 6)
        {
            if (undo || !confirmed) throw new Skip("Permanent cleanup skipped.");
            // Confirm backup storage is healthy even for the permanent action.
            Save(Load());
            int skipped = 0, count = 0;
            long bytes = 0;
            foreach (var file in files.TempFiles())
            {
                try
                {
                    if (files.IsLink(file)) { skipped++; continue; }
                    bytes += files.Remove(file); count++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { skipped++; }
            }
            return $"{count} removed, {bytes / 1048576d:F2} MB freed, {skipped} skipped";
        }
        var entries = Load();
        entries.TryGetValue(id, out var o);
        if (undo && o == null) throw new Skip("No saved change.");
        if (!undo && id is 3 or 4)
        {
            if (!Detection.Valid(files, path)) throw new Skip("Browse to Fortnite first.");
            if (o != null && !StringComparer.OrdinalIgnoreCase.Equals(path, o.Path)) throw new Skip("Undo the previous installation first.");
        }
        var panel = id == 8 ? display!.Inspect() : null;
        if (panel != null && !undo)
        {
            if (!confirmed) throw new Skip("Use the display card to test refresh rate.");
            if (o != null) throw new Skip("Undo your previous refresh change first.");
            if (panel.Maximum <= panel.Current.Hz) throw new Skip("Already at the highest matching refresh rate.");
        }
        var game = id == 7 ? games.Current() : null;
        if (id == 7 && !undo)
        {
            if (game == null) throw new Skip("Fortnite is not running.");
            if (o != null && !Same(o.Process!, game)) throw new Skip("Use Undo to clear the ended session first.");
            if (game.Priority == 256) throw new Skip("Realtime priority is unsupported.");
        }
        if (o == null)
        {
            o = new(path, Targets(id, path).Select(t => reg.Read(t.Key, t.Name)).ToArray(),
                id == 1 ? power.Active() : null, id == 1 && !power.Available(High) ? Guid.NewGuid() : null, game, panel?.Current);
            entries.Add(id, o);
        }
        Save(entries);
        string result = undo ? "Restored" : "Applied";
        if (id == 8)
        {
            var mode = undo ? o.Screen! : panel!.Current with { Hz = panel.Maximum };
            try
            {
                display!.Set(mode);
                if (display.Inspect().Current != mode) throw new IOException("Display change not verified. Backup retained.");
            }
            catch when (!undo)
            {
                // A driver can accept the switch and then fail the verification query.
                // Try an immediate rollback and leave the backup available for retry.
                display!.Set(o.Screen!);
                throw;
            }
            result += $" · {mode.Hz} Hz";
        }
        else if (id == 1)
        {
            if (undo)
            {
                power.Set(o.Plan!.Value);
                if (o.Copy is Guid copy && power.Available(copy)) power.Delete(copy);
            }
            else
            {
                if (o.Copy is Guid copy && !power.Available(copy)) power.Duplicate(High, copy);
                power.Set(o.Copy ?? High);
            }
        }
        else if (id == 7)
        {
            if (game == null || !Same(o.Process!, game)) result = "Previous process ended. Priority expired.";
            else games.Set(game, undo ? o.Process!.Priority : 128);
        }
        else
        {
            int i = 0;
            foreach (var t in Targets(id, o.Path))
            {
                var expected = undo ? o.Values[i] : t.Desired ?? Layers(reg.Read(t.Key, t.Name));
                reg.Write(t.Key, t.Name, expected);
                var actual = reg.Read(t.Key, t.Name);
                if (actual?.Type != expected?.Type || (expected != null && !expected.Data.SequenceEqual(actual!.Data)))
                    throw new IOException("Windows did not keep the registry change. Backup retained.");
                i++;
            }
        }
        if (undo) { entries.Remove(id); Save(entries); }
        return result;
    }
    static bool Same(Game a, Game b) => a.Id == b.Id && a.Started == b.Started;
}
