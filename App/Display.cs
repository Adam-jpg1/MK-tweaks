using System.Runtime.InteropServices;

// DEVMODEW: preserve the existing mode and request only DM_DISPLAYFREQUENCY.
sealed class Display : IDisplay
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    sealed class Device
    {
        public int Size = 840;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name = "";
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description = "";
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id = "";
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key = "";
    }
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    struct Mode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(72)] public int Fields;
        [FieldOffset(84)] public int Orientation;
        [FieldOffset(168)] public int Bits;
        [FieldOffset(172)] public int Width;
        [FieldOffset(176)] public int Height;
        [FieldOffset(180)] public int Flags;
        [FieldOffset(184)] public int Hz;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string? device, int index, [In, Out] Device info, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string device, int index, ref Mode mode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int ChangeDisplaySettingsEx(string device, ref Mode mode, IntPtr hwnd, int flags, IntPtr extra);
    static (string DeviceName, Mode Current, ScreenMode Screen, HashSet<int> Rates) Query()
    {
        for (int i = 0; i < 64; i++)
        {
            var d = new Device();
            if (!EnumDisplayDevices(null, i, d, 0)) break;
            if ((d.Flags & 5) != 5) continue;
            var monitor = new Device();
            if (!EnumDisplayDevices(d.Name, 0, monitor, 1) || string.IsNullOrWhiteSpace(monitor.Id) ||
                EnumDisplayDevices(d.Name, 1, new Device(), 1)) break;
            var m = new Mode { Size = 220 };
            if (!EnumDisplaySettings(d.Name, -1, ref m) || m.Hz <= 1 || (m.Flags & 2) != 0) break;
            var rates = new HashSet<int>();
            for (int j = 0; j < 10000; j++)
            {
                var option = new Mode { Size = 220 };
                if (!EnumDisplaySettings(d.Name, j, ref option)) break;
                if (m.Width == option.Width && m.Height == option.Height && m.Orientation == option.Orientation &&
                   m.Flags == option.Flags && m.Bits == option.Bits && option.Hz > 1) rates.Add(option.Hz);
            }
            if (!rates.Contains(m.Hz)) break;
            return (d.Name, m, new(monitor.Id, m.Width, m.Height, m.Bits, m.Orientation, m.Hz), rates);
        }
        throw new Skip("Cannot verify a single primary screen and its supported rates.");
    }
    public DisplayInfo Inspect() { var d = Query(); return new(d.Screen, d.Rates.Max()); }
    public void Set(ScreenMode mode)
    {
        var d = Query();
        if (!mode.SameScreen(d.Screen) || !d.Rates.Contains(mode.Hz)) throw new Skip("Reconnect the original display at its previous resolution.");
        if (mode.Hz == d.Screen.Hz) return;
        var m = d.Current;
        m.Hz = mode.Hz;
        m.Fields = 0x400000;
        if (ChangeDisplaySettingsEx(d.DeviceName, ref m, 0, 2, 0) != 0) throw new Skip("Windows rejected this refresh rate.");
        if (ChangeDisplaySettingsEx(d.DeviceName, ref m, 0, 0, 0) != 0 || Query().Screen != mode)
            throw new IOException("Could not confirm refresh rate. Use Undo to restore it.");
    }
}
