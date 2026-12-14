using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// Performance counters come from WMI, never from opening individual processes.
internal static class Scanner
{
    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, PageFile, PageFree, Virtual, VirtualFree, Extended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kb);
    static List<string[]> Query(string table, params string[] fields)
    {
        var locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic service = ((dynamic)locator).ConnectServer(".", @"root\cimv2");
        dynamic rows = service.ExecQuery($"SELECT {string.Join(",", fields)} FROM {table}", "WQL", 48);
        var result = new List<string[]>();
        foreach (dynamic row in rows)
        {
            var items = new List<string>();
            foreach (var field in fields)
                items.Add(Convert.ToString(row.Properties_.Item(field).Value, CultureInfo.InvariantCulture) ?? "");
            result.Add(items.ToArray());
        }
        return result;
    }
    static Adapter[] Cards() => Query("Win32_VideoController", "Name", "DriverVersion", "DriverDate")
        .Select(r => new Adapter(r[0], r[1], r[2].Length >= 8 && DateOnly.TryParseExact(r[2][..8], "yyyyMMdd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null)).ToArray();

    static LoadSample[] Load(int threads)
    {
        var output = new List<LoadSample>();
        foreach (var r in Query("Win32_PerfFormattedData_PerfProc_Process", "Name", "PercentProcessorTime", "WorkingSetPrivate", "IDProcess"))
        {
            if (!int.TryParse(r[3], out int pid) || pid <= 4 || pid == Environment.ProcessId ||
                r[0].StartsWith("Fortnite", StringComparison.OrdinalIgnoreCase) ||
                r[0].StartsWith("EasyAntiCheat", StringComparison.OrdinalIgnoreCase) ||
                r[0] is "Idle" or "_Total" or "Memory Compression") continue;
            if (!long.TryParse(r[1], out var cpu) || !long.TryParse(r[2], out var bytes)) continue;
            output.Add(new(r[0], Math.Min(100, (double)cpu / threads), bytes / 1048576));
        }
        return output.ToArray();
    }
    // Never contact an update server, accept an offer or change service settings.
    static string[] LocalDriverOffers()
    {
        dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", true)!)!;
        dynamic search = session.CreateUpdateSearcher();
        search.Online = false;
        search.CanAutomaticallyUpgradeService = false;
        dynamic result = search.Search("IsInstalled=0 and IsHidden=0 and Type='Driver'");
        if ((int)result.ResultCode != 2) throw new IOException("Offline search incomplete.");
        var titles = new List<string>();
        foreach (dynamic update in result.Updates)
        {
            if (string.Equals((string)update.DriverClass, "Display", StringComparison.OrdinalIgnoreCase))
                titles.Add((string)update.Title);
        }
        return titles.Distinct().Take(4).ToArray();
    }
    public static async Task<ScanData> Scan(string path, IDisplay display)
    {
        var snapshot = Task.Run(() => Read(path, display));
        var offers = Task.Run(() => Try(LocalDriverOffers));
        var data = await snapshot.WaitAsync(TimeSpan.FromSeconds(20));
        if (await Task.WhenAny(offers, Task.Delay(5000)) != offers) return data;
        return data with { Offers = await offers };
    }
    static T? Try<T>(Func<T?> read) where T : class
    {
        try { return read(); } catch (Exception) { return null; }
    }
    public static ScanData Read(string path, IDisplay display)
    {
        int threads = Environment.ProcessorCount;
        var mem = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        var cpu = Try(() => Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null)?.ToString()?.Trim());
        return new(cpu ?? "Unknown CPU", threads,
            GetPhysicallyInstalledSystemMemory(out var kb) ? (int)(kb / 1024) : null,
            GlobalMemoryStatusEx(ref mem) ? (int)(mem.Available / 1048576) : null,
            Try(() => Hardware.Ssd(path)), Try(Cards) ?? [], Try(display.Inspect), Try(() => Load(threads)));
    }
}
