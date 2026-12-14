public record ScreenMode(string Identity, int Width, int Height, int Depth, int Orientation, int Hz)
{
    public bool SameScreen(ScreenMode other) => this with { Hz = other.Hz } == other;
}
public record DisplayInfo(ScreenMode Current, int Maximum);
public interface IDisplay
{
    DisplayInfo Inspect();
    void Set(ScreenMode mode);
}
public record Adapter(string Name, string Version, DateOnly? Driver);
public record LoadSample(string App, double Cpu, long PrivateMB);
public record ScanData(string Cpu, int Threads, int? InstalledMB, int? FreeMB, string? Storage, Adapter[] Cards,
    DisplayInfo? Display, LoadSample[]? Load, string[]? Offers = null);
public record Advice(string Heading, string Detail, int Tweak = 0, string? Link = null);

public static class Recommendations
{
    public static IEnumerable<Advice> For(ScanData pc, DateOnly today)
    {
        if (pc.Display is { } display)
        {
            var m = display.Current;
            yield return new($"Primary display · {m.Width} × {m.Height} · {m.Hz} Hz",
                display.Maximum > m.Hz ? $"Windows offers {display.Maximum} Hz at this resolution. Higher refresh can make motion smoother but uses more power. Keep the change within 15 seconds or it reverts." : "Already at the highest matching rate reported by Windows.",
                display.Maximum > m.Hz ? 8 : 0);
        }
        else yield return new("Display · Unknown", "Check Advanced display manually. Cloned or interlaced modes are not switched.");
        yield return new($"{pc.Cpu} · {pc.Threads} logical processors",
            pc.Threads <= 4 ? "Few logical processors are available. Try Performance rendering and pause busy apps before testing Game Mode." : "Test Game Mode if other workloads compete for CPU time. Processor count alone cannot diagnose a bottleneck.", 2);
        if (pc.InstalledMB is int mb)
        {
            var detail = mb < 8192 ? "Below Epic’s 8 GB minimum. Expect memory pressure." : mb < 16384 ? "Below Epic’s recommended 16 GB. Try Performance mode and lower textures." : "Meets Epic’s 16 GB memory recommendation.";
            yield return new($"Memory · {mb / 1024d:0.#} GB installed", detail +
                (pc.FreeMB is int free ? $" {free:N0} MB available now." + (free < 2048 ? " Save work and pause unused apps before comparing." : "") : " Available memory unknown."));
        }
        else yield return new("Memory · Unknown", "Check Task Manager → Performance → Memory.");
        if (pc.Cards.Length == 0) yield return new("GPU · Unknown", "Check Device Manager → Display adapters.");
        foreach (var gpu in pc.Cards)
        {
            bool Has(string word) => gpu.Name.Contains(word, StringComparison.OrdinalIgnoreCase);
            string? url = Has("NVIDIA") ? "https://www.nvidia.com/en-us/drivers/" : Has("AMD") || Has("Radeon") ? "https://www.amd.com/en/support/download/drivers.html" :
                Has("Intel") ? "https://www.intel.com/content/www/us/en/support/detect.html" : null;
            var age = gpu.Driver is { } date && date <= today ? $"Driver dated {date:yyyy-MM-dd}. " + (today.DayNumber - date.DayNumber > 180 ?
                "Over six months old. Check for a compatible update. Age alone does not prove it is outdated." : "Check vendor releases if you see regressions.") : "Driver date unknown.";
            yield return new(gpu.Name + " · " + gpu.Version, age + " On laptops check the PC maker first." +
                (Has("GeForce") ? " Compare Reflex On in Fortnite if available." : Has("Radeon") ? " Review Anti-Lag only for supported profiles." : ""), 0, url);
        }
        yield return new("Windows driver catalog", pc.Offers switch
        {
            null => "Local update information unavailable. Check your vendor’s site.",
            [] => "No pending display drivers found in the local catalog. This does not prove the driver is current.",
            _ => "Windows lists a display driver for review. Check model and OEM compatibility before updating.\n" + string.Join("\n", pc.Offers)
        });
        if (pc.Cards.Length > 1) yield return new("Multiple video adapters", "If Fortnite uses the low-power adapter, try Windows’ high-performance preference and relaunch the game.", 3);
        yield return new("Fortnite drive · SSD " + (pc.Storage ?? "Unknown"),
            pc.Storage?.StartsWith("No ") == true ? "Windows reports a seek penalty. Epic recommends NVMe storage. Review storage if loading hitches persist." :
            pc.Storage == null ? "Locate Fortnite or check the storage controller." : "No seek penalty reported. This does not establish NVMe speed.");
        var heavy = pc.Load?.Where(p => p.Cpu >= 10 || p.PrivateMB >= 1024).OrderByDescending(p => p.Cpu).ThenByDescending(p => p.PrivateMB).Take(5).ToArray();
        yield return new("Other apps · one sample", heavy == null ? "Usage unavailable. Check Task Manager." : heavy.Length == 0 ? "No other sampled apps crossed 10% CPU or 1 GB private working set." :
            string.Join("\n", heavy.Select(p => $"{p.App}   ·   {p.Cpu:F1}% CPU   ·   {p.PrivateMB:N0} MB")) +
            "\nCheck Task Manager. Pause only apps you recognize after saving your work. Leave system and security tasks alone.");
    }
}
