using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// DEVMODEW display fields. Retain the whole native structure returned by Windows.
sealed class Rates
{
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    struct Mode
    {
        [FieldOffset(68)]
        public ushort size;
        [FieldOffset(72)]
        public uint fields;
        [FieldOffset(84)]
        public int rotation;
        [FieldOffset(168)]
        public int bits;
        [FieldOffset(172)]
        public int width;
        [FieldOffset(176)]
        public int height;
        [FieldOffset(180)]
        public int flags;
        [FieldOffset(184)]
        public int hz;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string name, int index, ref Mode mode);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int ChangeDisplaySettingsEx(string name, ref Mode mode, IntPtr hwnd, uint flags, IntPtr param);
    const uint DisplayFrequency = 0x400000, Test = 2, Save = 1, Temporary = 0;
    readonly string device;
    readonly MonitorTarget target;
    readonly Mode original;
    public readonly SortedSet<int> Options = new SortedSet<int>();
    public int Current
    {
        get
        {
            return original.hz;
        }
    }

    public string Resolution
    {
        get
        {
            return original.width + "×" + original.height;
        }
    }

    bool Get(int index, out Mode info)
    {
        info = new Mode
        {
            size = 220
        };
        return EnumDisplaySettings(device, index, ref info);
    }

    bool Compatible(Mode mode)
    {
        return mode.width == original.width && mode.height == original.height && mode.bits == original.bits && mode.rotation == original.rotation && (mode.flags & 2) == (original.flags & 2);
    }

    int Change(int hz, uint flags)
    {
        Mode mode = original;
        mode.fields = DisplayFrequency; // DM_DISPLAYFREQUENCY
        mode.hz = hz;
        return ChangeDisplaySettingsEx(device, ref mode, IntPtr.Zero, flags, IntPtr.Zero);
    }

    public Rates(Panel panel)
    {
        device = panel.DisplayName;
        target = panel.Target;
        if (!Get(-1, out original) || original.hz < 2)
            throw new Exception("Windows не сообщила частоту обновления.");
        Mode mode;
        for (int i = 0; Get(i, out mode); i++)
        {
            if (Compatible(mode) && mode.hz > 1 && !Options.Contains(mode.hz) && Change(mode.hz, Test) == 0)
                Options.Add(mode.hz);
        }

        Options.Add(Current);
    }

    public bool Matches(int hz)
    {
        Mode now;
        return target.On(Panel.Devices(), device) && Get(-1, out now) && Compatible(now) && now.hz == hz;
    }

    public void TryRate(int hz)
    {
        if (hz == Current || !Options.Contains(hz) || !Matches(Current) || Change(hz, Test) != 0 || Change(hz, Temporary) != 0)
            throw new Exception("Windows отклонила смену частоты. Обновите список режимов.");
    }

    public bool Keep(int hz)
    {
        return Options.Contains(hz) && Matches(hz) && Change(hz, Save) == 0;
    }

    public bool Restore()
    {
        if (Matches(Current))
            return true;
        Mode now;
        if (!target.On(Panel.Devices(), device) || !Get(-1, out now) || !Compatible(now))
            return false;
        return Change(Current, Temporary) == 0 && Matches(Current);
    }
}
