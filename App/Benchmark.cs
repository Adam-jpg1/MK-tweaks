using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

internal sealed class Benchmark : IBenchmark
{
    const int Delay = 8, MaxTrace = 65 * 1024 * 1024;
    const string IntelHash = "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a";
    static int GamePid()
    {
        // GetProcessesByName obtains the system process snapshot. Only use the ID,
        // never Process.Handle, modules, timings, priority, memory or image path.
        var snapshot = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Detection.Exe));
        try
        {
            if (snapshot.Length != 1) throw new Skip("Start one Fortnite session and load into a match first.");
            return snapshot[0].Id;
        }
        finally { foreach (var p in snapshot) p.Dispose(); }
    }

    public async Task<Frames> Record(IProgress<string> progress, CancellationToken cancel)
    {
        int pid = GamePid();
        byte[] data;
        try { data = await DxgiTrace.Record(pid, Frames.Duration, Delay, progress, cancel); }
        catch (Win32Exception e) when (e.NativeErrorCode is 5 or 1314)
        {
            progress.Report("Windows requires permission to record graphics events. Only the recorder will elevate.");
            data = await Elevated(pid, progress, cancel);
        }
        if (GamePid() != pid) throw new Skip("Fortnite restarted. Repeat the recording.");
        progress.Report("Analyzing the trace with Intel PresentMon…");
        return await Analyze(data, pid, Frames.Duration, cancel);
    }

    // Keep the optimizer asInvoker. The helper accepts only a random pipe identifier,
    // independently selects the game PID, and cannot be told which file to open or write.
    public static async Task<int> Helper(Guid id)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", "MKCapture-" + id.ToString("N"), PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(8000);
            using var output = new BinaryWriter(pipe, System.Text.Encoding.UTF8, true);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(55));
            _ = WatchDisconnect(pipe, stop);
            try
            {
                var pid = GamePid();
                output.Write(pid);
                var bytes = await DxgiTrace.Record(pid, Frames.Duration, Delay, null, stop.Token);
                output.Write(bytes.Length);
                await pipe.WriteAsync(bytes, stop.Token);
                return 0;
            }
            catch (Exception ex)
            {
                output.Write(-1); output.Write(ex.Message); return 1;
            }
        }
        catch { return 2; }
    }
    static async Task WatchDisconnect(Stream pipe, CancellationTokenSource source)
    {
        try { await pipe.ReadExactlyAsync(new byte[1]); } catch (IOException) { } catch (ObjectDisposedException) { }
        try { source.Cancel(); } catch (ObjectDisposedException) { }
    }

    static async Task<byte[]> Elevated(int pid, IProgress<string> progress, CancellationToken cancel)
    {
        var id = Guid.NewGuid().ToString("N");
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        using var pipe = NamedPipeServerStreamAcl.Create("MKCapture-" + id, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 4096, 4096, security);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        using var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--mk-capture " + id)
        { UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory })!;
        timeout.CancelAfter(TimeSpan.FromSeconds(65));
        await pipe.WaitForConnectionAsync(timeout.Token);
        byte[] field = new byte[4];
        async Task<int> ReadNumber()
        {
            await pipe.ReadExactlyAsync(field, timeout.Token);
            int value = BitConverter.ToInt32(field);
            if (value == -1) throw new IOException(new BinaryReader(pipe).ReadString());
            return value;
        }
        if (await ReadNumber() != pid) throw new Skip("Game session changed. Try again.");
        var pending = ReadNumber();
        for (int i = Delay + Frames.Duration; i > 0 && !pending.IsCompleted; i--)
        {
            progress.Report(i > Frames.Duration ? $"Return to Fortnite now. Recording starts in {i - Frames.Duration} s." : $"Recording · {i} s remaining");
            await Task.WhenAny(pending, Task.Delay(1000, timeout.Token));
            timeout.Token.ThrowIfCancellationRequested();
        }
        int size = await pending;
        if (size <= 0 || size > MaxTrace) throw new IOException("Invalid trace length.");
        var bytes = new byte[size];
        await pipe.ReadExactlyAsync(bytes, timeout.Token);
        return bytes;
    }

    static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream("Intel." + name)!;
    public static string Notice() { using var r = new StreamReader(Resource("Notice")); return r.ReadToEnd(); }
    internal static async Task<Frames> Analyze(byte[] data, int pid, int duration, CancellationToken token)
    {
        var dir = Directory.CreateTempSubdirectory("MK-").FullName;
        string exe = Path.Combine(dir, "PresentMon.exe"), etl = Path.Combine(dir, "frames.etl"), csv = Path.Combine(dir, "frames.csv");
        try
        {
            await File.WriteAllBytesAsync(etl, data, token);
            using (var input = Resource("PresentMon"))
            using (var target = new FileStream(exe, FileMode.CreateNew, FileAccess.Write)) await input.CopyToAsync(target, token);
            using var locked = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (Convert.ToHexStringLower(SHA256.HashData(locked)) != IntelHash) throw new IOException("PresentMon integrity check failed.");
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = dir, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var arg in new[]{"--etl_file",etl,"--process_id",pid.ToString(),"--output_file",csv,"--v1_metrics",
                "--no_track_display","--no_track_gpu","--no_track_input","--no_console_stats"})
                start.ArgumentList.Add(arg);
            using var tool = Process.Start(start)!;
            var errors = tool.StandardError.ReadToEndAsync();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            try { await tool.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { if (!tool.HasExited) tool.Kill(); await tool.WaitForExitAsync(); throw; }
            string details = (await errors).Trim();
            if (tool.ExitCode != 0 || !File.Exists(csv))
                throw new IOException($"PresentMon returned no usable run ({tool.ExitCode}). {details}");
            return Frames.Read(File.ReadLines(csv), pid, duration);
        }
        finally
        {
            foreach (string file in new[] { etl, csv, exe }) File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
