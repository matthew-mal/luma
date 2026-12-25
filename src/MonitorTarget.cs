using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

sealed class MonitorTarget
{
    internal const string MSI = "MSI3BC8";
    public readonly string Id, Device, Model, Name;
    public readonly bool Primary, Mirrored;
    public bool Extended { get { return Model == MSI; } }
    public string Number { get { return new string(Device.Where(char.IsDigit).ToArray()); } }
    public string Label { get { return (Number == "" ? "" : Number + "  ·  ") + Name; } }

    public MonitorTarget(string id, string device, string model, string name, bool primary, bool mirrored = false)
    {
        Id = id;
        Device = device;
        Model = model;
        Name = model == MSI ? "MSI MAG 245F X24" : string.IsNullOrWhiteSpace(name) ? model : name;
        Primary = primary;
        Mirrored = mirrored;
    }

    public static MonitorTarget Default(IEnumerable<MonitorTarget> list)
    {
        return list.Where(x => !x.Mirrored).OrderByDescending(x => x.Extended)
            .ThenByDescending(x => x.Primary).ThenBy(x => x.Device).FirstOrDefault();
    }

    // Only the digest is stored locally. Neither device paths nor EDID are exported.
    public static string Key(string path)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()))).Replace("-", "");
    }

    public static string FriendlyName(byte[] edid)
    {
        if (edid == null || edid.Length < 128) return null;
        for (int i = 54; i <= 108; i += 18)
        {
            if (edid[i] != 0 || edid[i+1] != 0 || edid[i+3] != 0xfc) continue;
            return new string(Encoding.ASCII.GetString(edid,i+5,13).TakeWhile(c => c >= ' ' && c < 127).ToArray()).Trim();
        }
        return null;
    }

    public static MonitorTarget FromPath(string path, string device, bool primary, bool mirrored)
    {
        var parts = path.Split('#');
        if (parts.Length < 3 || string.IsNullOrWhiteSpace(parts[1]) || string.IsNullOrWhiteSpace(parts[2])) return null;
        string model = parts[1].ToUpperInvariant();
        string name = null;
        try
        {
            string key = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\DISPLAY\" +
                model + @"\" + parts[2] + @"\Device Parameters";
            name = FriendlyName(Microsoft.Win32.Registry.GetValue(key, "EDID", null) as byte[]);
        }
        catch (Exception) { }
        return new MonitorTarget(Key(path), device, model, name, primary, mirrored);
    }

    public bool On(IEnumerable<MonitorTarget> list, string device)
    {
        var matches = list.Where(m => m.Id == Id).ToArray();
        return matches.Length == 1 && !matches[0].Mirrored && matches[0].Device == device && matches[0].Model == Model;
    }
}
