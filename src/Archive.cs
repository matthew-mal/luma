using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

// Three rollback slots. Each holds an executable, its configuration and their checksums.
sealed class PreviousBuild
{
    readonly string file;
    public PreviousBuild(string exe,int slot=0) { file = exe + ".previous" + (slot==0?"":"."+slot); }
    public static void Rotate(string exe)
    {
        for(int i=2;i>=1;i--)
        {
            var prior=new PreviousBuild(exe,i-1);
            if (prior.Available()==null) continue;
            new PreviousBuild(exe,i).Capture(prior.file,prior.file+".xml");
        }
    }

    static string Sum(byte[] bytes)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes));
    }

    public static Version Inspect(string path)
    {
        var info = AssemblyName.GetAssemblyName(path);
        if (info.Name != "Luma") throw new InvalidDataException("Файл копии не принадлежит Luma.");
        return info.Version;
    }

    public void Capture(string backup, string settings)
    {
        var exe = File.ReadAllBytes(backup);
        var xml = File.Exists(settings) ? File.ReadAllBytes(settings) : new byte[0];
        File.WriteAllBytes(file, exe);
        File.WriteAllBytes(file + ".xml", xml);
        File.WriteAllLines(file + ".sha256", new[] { Sum(exe), Sum(xml) });
    }

    public Version Read(out byte[] data, out byte[] xml)
    {
        data = File.ReadAllBytes(file);
        xml = File.ReadAllBytes(file + ".xml");
        if (!File.ReadAllLines(file + ".sha256").SequenceEqual(new[] { Sum(data), Sum(xml) }))
            throw new InvalidDataException("Копия повреждена. Откат отменён.");
        return Inspect(file);
    }

    public Version Available()
    {
        try
        {
            byte[] data, xml;
            var version = Read(out data, out xml);
            return version < Releases.Installed ? version : null;
        }
        catch (Exception) { return null; }
    }

    public static void Restore(string config, byte[] old, Action install)
    {
        bool existed = File.Exists(config);
        if (existed) File.Copy(config, config + ".before-rollback", true);
        try
        {
            if (old.Length != 0) File.WriteAllBytes(config, old);
            else if (existed) File.Delete(config);
            install();
        }
        catch
        {
            if (existed) File.Copy(config + ".before-rollback", config, true);
            else if (File.Exists(config)) File.Delete(config);
            throw;
        }
    }
}
