using System.ComponentModel;
using System.Runtime.InteropServices;

// x64 WNODE_HEADER and EVENT_TRACE_PROPERTIES, including space for both UTF-16 names.
// Use a private, short-lived session name. Never reconfigure somebody else's logger.
internal static class DxgiTrace
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    sealed class Properties
    {
        public uint Size, ProviderId;
        public ulong HistoricalContext, TimeStamp;
        public Guid Session;
        public uint Clock = 1, Flags = 0x20000; // QPC, WNODE_FLAG_TRACED_GUID
        public uint BufferKB = 64, MinBuffers = 4, MaxBuffers = 32, MaxFileMB = 64, Mode = 1, Flush = 1, Enables, Age;
        public uint Buffers, Free, EventsLost, Written, FileLost, LiveLost;
        public IntPtr Thread;
        public uint FileOffset = 120 + 256, NameOffset = 120;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name = "";
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1024)] public string File = "";
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Filter { public ulong Pointer; public uint Size, Type; }
    [StructLayout(LayoutKind.Sequential)]
    struct Parameters
    {
        public uint Version, Properties, Flags;
        public Guid Source;
        public IntPtr Filter;
        public uint Count;
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint StartTraceW(out ulong trace, string name, [In, Out] Properties properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint ControlTraceW(ulong trace, string? name, [In, Out] Properties properties, uint action);
    [DllImport("advapi32.dll")]
    static extern uint EnableTraceEx2(ulong trace, in Guid provider, uint control, byte level, ulong any, ulong all, uint timeout, in Parameters parameters);
    static void Check(uint status)
    {
        if (status != 0) throw new Win32Exception((int)status);
    }
    static void Enable(ulong handle, int pid)
    {
        var dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        var data = Marshal.AllocHGlobal(4);
        var descriptor = Marshal.AllocHGlobal(Marshal.SizeOf<Filter>());
        try
        {
            Marshal.WriteInt32(data, pid);
            Marshal.StructureToPtr(new Filter { Pointer = (ulong)data.ToInt64(), Size = 4, Type = 0x80000004 }, descriptor, false);
            var args = new Parameters { Version = 2, Filter = descriptor, Count = 1 };
            Check(EnableTraceEx2(handle, dxgi, 1, 5, 2, 0, 5000, args));
        }
        finally { Marshal.FreeHGlobal(descriptor); Marshal.FreeHGlobal(data); }
    }

    public static async Task<byte[]> Record(int pid, int seconds, int delay, IProgress<string>? progress, CancellationToken cancel)
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".etl");
        if (file.Length >= 1024 || Marshal.OffsetOf<Properties>("FileOffset").ToInt32() != 112)
            throw new IOException("Unsupported trace path or platform.");
        var props = new Properties { File = file, Name = "MK-DXGI-" + Guid.NewGuid().ToString("N"), Size = (uint)Marshal.SizeOf<Properties>() };
        try
        {
            Check(StartTraceW(out var handle, props.Name, props));
            try
            {
                for (int i = delay; i > 0; i--)
                {
                    progress?.Report($"Return to Fortnite now. Recording starts in {i} s.");
                    await Task.Delay(1000, cancel);
                }
                Enable(handle, pid);
                for (int i = seconds; i > 0; i--)
                {
                    progress?.Report($"Recording · {i} s remaining");
                    await Task.Delay(1000, cancel);
                }
            }
            finally
            {
                // ControlTrace outputs counters in this buffer. Never stop by an unrelated name.
                props.FileOffset = 0;
                Check(ControlTraceW(handle, null, props, 1));
            }
            if (props.EventsLost != 0 || props.FileLost != 0) throw new IOException("Windows lost trace events. Please repeat the run.");
            return await File.ReadAllBytesAsync(file, cancel);
        }
        finally { File.Delete(file); }
    }
}
