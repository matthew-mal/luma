using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

sealed partial class Panel : IDisposable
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

    public MonitorTarget Target { get; private set; }

    // Resolve the interface every time. Windows may reuse DISPLAY1 for a different device.
    static Dictionary<MonitorTarget, IntPtr> Enumerate()
    {
        var result = new Dictionary<MonitorTarget, IntPtr>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate (IntPtr m, IntPtr dc, IntPtr rect, IntPtr data)
        {
            Info i = new Info();
            i.size = Marshal.SizeOf(i);
            if (!GetMonitorInfo(m, ref i)) return true;
            var paths = new List<string>();
            for (uint index = 0; index < 64; index++)
            {
                var d = new Device();
                d.size = Marshal.SizeOf(d);
                if (!EnumDisplayDevices(i.device, index, ref d, 1)) break;
                if ((d.flags & 1) != 0 && !string.IsNullOrEmpty(d.id)) paths.Add(d.id);
            }
            uint count;
            bool ambiguous = paths.Count > 1 || GetNumberOfPhysicalMonitorsFromHMONITOR(m, out count) && count > 1;
            foreach (var path in paths)
            {
                var target = MonitorTarget.FromPath(path, i.device, (i.flags & 1) != 0, ambiguous);
                if (target != null) result.Add(target, m);
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static MonitorTarget[] Devices()
    {
        return Enumerate().Keys.OrderBy(x => x.Device).ToArray();
    }

    // All DDC transactions own one slot, including readback and failed opens.
    static readonly System.Threading.SemaphoreSlim bus = new System.Threading.SemaphoreSlim(1,1);
    bool ownsSlot;
    public Panel(MonitorTarget target)
    {
        if (!bus.Wait(8000)) throw new TimeoutException("Монитор занят. Повторите попытку.");
        ownsSlot=true;
        try { Open(target); }
        catch { Dispose(); throw; }
    }

    void Open(MonitorTarget target)
    {
        var devices = Enumerate();
        var match = devices.Keys.FirstOrDefault(x => target != null && x.Id == target.Id);
        if (match == null || !target.On(devices.Keys, match.Device))
            throw new InvalidOperationException("Монитор недоступен. Проверьте подключение или выберите другой экран.");
        Target = match;
        DisplayName = match.Device;
        var monitor = devices[match];
        uint count;
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out count) || count != 1) return;
        var physical = new Physical[1];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, 1, physical)) return;
        handle = physical[0].h;
        found = true;
    }

    internal static int Percent(int raw, int max)
    {
        return max <= 0 || max > 65535 || raw < 0 || raw > max ? -1 :
            (int)Math.Round(100.0 * raw / max, MidpointRounding.AwayFromZero);
    }

    internal static int Raw(int percent, int max)
    {
        return percent < 0 || percent > 100 || max <= 0 || max > 65535 ? -1 :
            (int)Math.Round((double)percent * max / 100, MidpointRounding.AwayFromZero);
    }

    internal static bool Supports(bool extended, byte code)
    {
        return code == Brightness || extended && (code == ColorPreset || code == OsdLanguage);
    }

    int maximum;
    public int Expected(byte code, int value)
    {
        return code == Brightness ? Percent(Raw(value, maximum), maximum) : value;
    }

    public int Read(byte code, out int max)
    {
        max = 0;
        if (!found || !Supports(Target.Extended, code)) return -1;
        uint t, v, x;
        bool ok = GetVCPFeatureAndVCPFeatureReply(handle, code, out t, out v, out x);
        if (code == Brightness)
        {
            int level = ok ? Percent((int)v,(int)x) : -1;
            if (level >= 0) { maximum = (int)x; max = 100; }
            return level;
        }
        max = (int)x;
        return ok ? (int)v : -1;
    }

    [DllImport("dxva2")]
    static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
    public bool Write(byte code, int value)
    {
        if (!found || value < 0 || !Supports(Target.Extended, code))
            return false;
        switch (code)
        {
            case Brightness:
                int ignored;
                if (maximum == 0 && Read(Brightness, out ignored) < 0) return false;
                value = Raw(value, maximum);
                if (value < 0) return false;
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
        if (!ownsSlot) return;
        try { if (found) DestroyPhysicalMonitor(handle); }
        finally { found = ownsSlot = false; bus.Release(); }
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
