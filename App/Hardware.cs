using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class Hardware
{
    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kb);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, int mode, int flags, IntPtr template);
    [DllImport("kernel32.dll")] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int len, [Out] byte[] output, int size, out int read, IntPtr overlap);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetVolumePathName(string path, System.Text.StringBuilder root, int size);
    internal static string? Ssd(string path)
    {
        var root = new System.Text.StringBuilder(1024);
        if (path == "" || !GetVolumePathName(path, root, 1024) || root.Length != 3 || new DriveInfo(root.ToString()).DriveType != DriveType.Fixed) return null;
        using var h = CreateFile(@"\\.\" + root.ToString()[..2], 0, 7, 0, 3, 0, 0);
        byte[] query = new byte[12], answer = new byte[12];
        query[0] = 7;
        if (h.IsInvalid || !DeviceIoControl(h, 0x2d1400, query, 12, answer, 12, out int read, 0) || read < 9) return null;
        return answer[8] == 0 ? "Yes (no seek penalty)" : "No (seek penalty)";
    }
    static string Gpu()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")!;
        return string.Join(", ", k.GetSubKeyNames().Where(n => int.TryParse(n, out _)).Select(n =>
        {
            using var sub = k.OpenSubKey(n); return sub?.GetValue("DriverDesc") as string;
        }).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct());
    }
    public static string Info(string path)
    {
        string Get(Func<string?> read) { try { var s = read(); if (!string.IsNullOrWhiteSpace(s)) return s; } catch { } return "Unknown"; }
        var cpu = Get(() => Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null)?.ToString());
        var ram = Get(() => GetPhysicallyInstalledSystemMemory(out ulong kb) ? $"{kb / 1048576d:0.#} GB" : null);
        var v = Environment.OSVersion.Version;
        return $"CPU    {cpu}\n\nGPU    {Get(Gpu)}\n\nRAM    {ram}\n\nWindows    {(v.Build >= 22000 ? 11 : 10)}   ·   build {v.Build}\n\nFortnite SSD    {Get(() => Ssd(path))}";
    }
}
