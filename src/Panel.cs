using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

sealed class Panel : IDisposable
{
    public const byte Brightness = 0x10, ColorPreset = 0x14, OsdLanguage = 0xCC;
    // MSI MAG 245F X24 (MSI3BC8) replies to VCP 0x14 with different
    // values than it accepts. Translate replies only, never outgoing writes.
    public static int ColorCommand(int reply)
    {
        switch (reply)
        {
            case 0x08:
                return 0x04;
            case 0x06:
                return 0x05;
            case 0x05:
                return 0x08;
            case 0x01:
                return 0x0B;
            default:
                return reply < 0 ? -1 : 256 + reply;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Physical
    {
        public IntPtr h;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string name;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Info
    {
        public int size;
        public System.Drawing.Rectangle monitor, work;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Device
    {
        public int size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string description;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string key;
    }

    delegate bool Callback(IntPtr m, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32")]
    static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr rect, Callback cb, IntPtr data);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr m, ref Info i);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name, uint idx, ref Device dev, uint flags);
    [DllImport("dxva2")]
    static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint count);
    [DllImport("dxva2")]
    static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint count, [Out] Physical[] p);
    [DllImport("dxva2")]
    static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2")]
    static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, out uint type, out uint value, out uint max);

    // A successful driver call can return a zero handle. Track ownership separately.
    IntPtr handle;
    bool found;
    public string DisplayName { get; private set; }

    public Panel()
    {
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate (IntPtr m, IntPtr dc, IntPtr rect, IntPtr data)
        {
            Info i = new Info();
            i.size = Marshal.SizeOf(i);
            Device d = new Device();
            d.size = Marshal.SizeOf(d);
            if (!GetMonitorInfo(m, ref i) || !EnumDisplayDevices(i.device, 0, ref d, 0))
                return true;
            if (!d.id.StartsWith(@"MONITOR\MSI3BC8\", StringComparison.OrdinalIgnoreCase))
                return true;
            uint n;
            bool got = GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n);
            if (!got || n != 1)
                return true;
            Physical[] a = new Physical[n];
            if (!GetPhysicalMonitorsFromHMONITOR(m, n, a))
                return true;
            found = true;
            handle = a[0].h;
            DisplayName = i.device;
            return false;
        }, IntPtr.Zero);
        if (!found)
            throw new Exception("Не найден MSI MAG 245F X24. Проверьте подключение.");
    }

    public int Read(byte code, out int max)
    {
        uint t, v, x;
        bool ok = GetVCPFeatureAndVCPFeatureReply(handle, code, out t, out v, out x);
        max = (int)x;
        return ok ? (int)v : -1;
    }

    [DllImport("dxva2")]
    static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
    public bool Write(byte code, int value)
    {
        if (!found || value < 0)
            return false;
        switch (code)
        {
            case Brightness:
                if (value > 100)
                    return false;
                break;
            case ColorPreset:
                if (value != 4 && value != 5 && value != 8 && value != 11)
                    return false;
                break;
            case OsdLanguage:
                if (!Languages.ContainsKey(value))
                    return false;
                break;
            default:
                return false;
        }

        return SetVCPFeature(handle, code, (uint)value);
    }

    public void Dispose()
    {
        if (found)
            DestroyPhysicalMonitor(handle);
        found = false;
    }

    // Named VCP 0xCC values advertised by the MSI3BC8 firmware.
    public static readonly Dictionary<int, string> Languages = new Dictionary<int, string>
    {
        { 9, "Русский" },
        { 2, "English" },
        { 0x24, "Українська" },
        { 4, "Deutsch" },
        { 3, "Français" },
        { 10, "Español" },
        { 5, "Italiano" },
        { 8, "Português" },
        { 12, "Türkçe" },
        { 0x1E, "Polski" },
        { 0x12, "Čeština" },
        { 0x21, "Slovenčina" },
        { 0x1A, "Magyar" },
        { 0x14, "Nederlands" },
        { 11, "Svenska" },
        { 0x13, "Dansk" },
        { 0x1D, "Norsk" },
        { 0x16, "Suomi" },
        { 15, "Арабский" },
        { 0x18, "Иврит" },
        { 0x19, "Хинди" },
        { 0x23, "Тайский" },
        { 0x25, "Вьетнамский" },
        { 6, "Японский" },
        { 7, "Корейский" },
        { 13, "Китайский (упр.)" },
        { 1, "Китайский (трад.)" }
    };
}
