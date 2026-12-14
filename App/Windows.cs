global using System.IO;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Text.RegularExpressions;

class Disk : IFiles
{
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MKOptimizer");
    public string? Read(string name)
    {
        try { return File.ReadAllText(Path.Combine(Root, name)); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }
    public void Save(string name, string text)
    {
        Directory.CreateDirectory(Root);
        string temp = Path.Combine(Root, Guid.NewGuid() + ".tmp");
        try
        {
            using (var s = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                s.Write(System.Text.Encoding.UTF8.GetBytes(text)); s.Flush(true);
            }
            File.Move(temp, Path.Combine(Root, name), true);
        }
        finally { File.Delete(temp); }
    }
    public bool Exists(string path) => File.Exists(path);
    public IEnumerable<string> Items()
    {
        const string dir = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests";
        try { return Directory.GetFiles(dir, "*.item"); } catch { return []; }
    }
    public bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    public IEnumerable<string> TempFiles()
    {
        var dir = new DirectoryInfo(Environment.GetEnvironmentVariable("TEMP") ?? throw new Skip("TEMP is unset."));
        var safe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        if (!StringComparer.OrdinalIgnoreCase.Equals(Path.TrimEndingDirectorySeparator(dir.FullName), safe))
            throw new Skip("Custom TEMP location. Cleanup skipped for safety.");
        for (var d = dir; d != null; d = d.Parent) if (IsLink(d.FullName)) throw new Skip("TEMP contains a link.");
        return Directory.GetFileSystemEntries(safe);
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, int mode, int flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte delete, uint length);
    public long Remove(string file)
    {
        var f = new FileInfo(file);
        if ((f.Attributes & (FileAttributes.Directory | FileAttributes.System | FileAttributes.ReparsePoint)) != 0 ||
          f.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-7) || StringComparer.OrdinalIgnoreCase.Equals(file, Environment.ProcessPath))
            throw new IOException();
        // Open exclusively and inspect the same handle that will be deleted.
        // FILE_FLAG_OPEN_REPARSE_POINT prevents following a swapped file link.
        const int OpenReparsePoint = 0x00200000, FileDispositionInfo = 4;
        const uint DeleteAndReadAttributes = 0x10080;
        using var h = CreateFile(file, DeleteAndReadAttributes, 0, 0, 3, OpenReparsePoint, 0);
        if (h.IsInvalid || (File.GetAttributes(h) & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Directory)) != 0 ||
            File.GetLastWriteTimeUtc(h) > DateTime.UtcNow.AddDays(-7)) throw new IOException();
        var length = RandomAccess.GetLength(h);
        byte delete = 1;
        if (!SetFileInformationByHandle(h, FileDispositionInfo, ref delete, 1)) throw new IOException();
        return length;
    }
}
class Settings : IRegs
{
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern int RegQueryValueEx(SafeRegistryHandle h, string n, IntPtr reserved, out uint type, byte[]? data, ref int size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern int RegSetValueEx(SafeRegistryHandle h, string n, int reserved, uint type, byte[] data, int size);
    static void Check(int code) { if (code != 0) throw new Win32Exception(code); }
    public Raw? Read(string path, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        if (key == null) return null;
        int size = 0;
        int rc = RegQueryValueEx(key.Handle, name, 0, out _, null, ref size);
        if (rc == 2) return null;
        Check(rc);
        byte[] bytes = new byte[size];
        Check(RegQueryValueEx(key.Handle, name, 0, out uint type, bytes, ref size));
        return new(type, bytes[..size]);
    }
    public void Write(string path, string name, Raw? value)
    {
        if (value == null) { using var k = Registry.CurrentUser.OpenSubKey(path, true); k?.DeleteValue(name, false); return; }
        using var key = Registry.CurrentUser.CreateSubKey(path);
        Check(RegSetValueEx(key.Handle, name, 0, value.Type, value.Data, value.Data.Length));
    }
}
class Plans : IPower
{
    static string Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        })!;
        var output = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(10000)) { p.Kill(); throw new IOException("Power settings timed out."); }
        if (p.ExitCode != 0) throw new Skip("Power plan unsupported or blocked by Windows. Check Power Options.");
        return output.Result;
    }
    public Guid Active() => Guid.Parse(Regex.Match(Run("/getactivescheme"), @"[\da-fA-F]{8}-(?:[\da-fA-F]{4}-){3}[\da-fA-F]{12}").Value);
    public bool Available(Guid id) => Run("/list").Contains(id.ToString(), StringComparison.OrdinalIgnoreCase);
    public void Duplicate(Guid from, Guid to) => Run($"/duplicatescheme {from} {to}");
    public void Set(Guid id) { Run("/setactive " + id); if (Active() != id) throw new IOException("Windows did not switch plans."); }
    public void Delete(Guid id) => Run("/delete " + id);
}
class Games : IGames
{
    const string Name = "FortniteClient-Win64-Shipping";
    public Game? Current()
    {
        using var p = Find();
        return p == null ? null : new(p.Id, p.StartTime.ToUniversalTime().Ticks, (int)p.PriorityClass);
    }
    static Process? Find()
    {
        var all = Process.GetProcessesByName(Name);
        foreach (var extra in all.Skip(1)) extra.Dispose();
        return all.FirstOrDefault();
    }
    public bool Running() { using var p = Find(); return p != null; }
    public void Set(Game g, int priority)
    {
        using var p = Process.GetProcessById(g.Id);
        if (p.ProcessName != Name || p.StartTime.ToUniversalTime().Ticks != g.Started || priority == 256)
            throw new Skip("Session changed or unsupported priority.");
        p.PriorityClass = (ProcessPriorityClass)priority;
    }
}
