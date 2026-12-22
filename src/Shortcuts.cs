using System;
using System.IO;

static class Shortcuts
{
    public static bool StartupEnabled(string folder, string exe)
    {
        string path = Path.Combine(folder, "Luma.lnk");
        if (!File.Exists(path)) return false;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        dynamic link = shell.CreateShortcut(path);
        if (!SamePath((string)link.TargetPath, exe))
            throw new IOException("Ярлык автозапуска принадлежит другой копии Luma.");
        return true;
    }

    // Windows Script Host may return an 8.3 path for non-ASCII profile names.
    public static bool SamePath(string a, string b)
    {
        return !string.IsNullOrEmpty(a) && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }

    public static void Shortcut(string folder, string exe, bool create, bool startup)
    {
        string path = Path.Combine(folder, "Luma.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        dynamic link = shell.CreateShortcut(path);
        if (File.Exists(path) && !SamePath((string)link.TargetPath, exe))
            throw new IOException("Ярлык уже используется другой программой: " + path);
        if (create)
        {
            link.TargetPath = exe;
            link.WorkingDirectory = Path.GetDirectoryName(exe);
            link.Arguments = startup ? "--tray" : "";
            link.IconLocation = exe + ",0";
            link.Save();
        }
        else if (File.Exists(path))
            File.Delete(path);

    }
}
