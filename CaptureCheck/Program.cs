using System.Runtime.InteropServices;

// Dedicated software swap chain in this process only. No game, registry,
// display setting or power changes. Exercise the real ETW and Intel CSV path.
internal static class Program
{
    [StructLayout(LayoutKind.Sequential)]
    struct Description
    {
        public uint Width, Height, Hz, Divisor, Format, Scan, Scaling, Samples, Quality, Usage, Buffers;
        public IntPtr Window;
        public int Windowed;
        public uint Effect, Flags;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(int ex, string type, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr arg);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driver, IntPtr module, int flags, IntPtr levels, int count, int sdk,
        ref Description description, out IntPtr swap, out IntPtr device, out int level, out IntPtr context);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Present(IntPtr swap, uint interval, uint flags);
    static void Main()
    {
        var hwnd = CreateWindowEx(0, "STATIC", "MK capture check", 0x10000000, 0, 0, 160, 120, 0, 0, 0, 0);
        if (hwnd == 0) throw new Exception("No window");
        var d = new Description { Width = 160, Height = 120, Format = 28, Samples = 1, Usage = 32, Buffers = 2, Window = hwnd, Windowed = 1 };
        Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(0, 5, 0, 0, 0, 0, 7, ref d, out var swap, out var device, out _, out var context));
        try
        {
            var present = Marshal.GetDelegateForFunctionPointer<Present>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(swap), 8 * IntPtr.Size));
            var trace = DxgiTrace.Record(Environment.ProcessId, 5, 0, null, CancellationToken.None);
            while (!trace.IsCompleted)
            {
                Marshal.ThrowExceptionForHR(present(swap, 0, 0));
                Thread.Sleep(12);
            }
            var bytes = trace.GetAwaiter().GetResult();
            Console.WriteLine($"Trace bytes {bytes.Length}");
            var result = Benchmark.Analyze(bytes, Environment.ProcessId, 5, CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine("Synthetic Windows graphics workload only. " + result.Summary);
        }
        finally
        {
            Marshal.Release(context); Marshal.Release(device); Marshal.Release(swap); DestroyWindow(hwnd);
        }
    }
}
