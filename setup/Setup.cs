using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Luma Setup")]
[assembly: AssemblyVersion("1.1.0.0")]
static class Setup
{
    const string Title = "Установка Luma";
    // Windows Script Host may return an 8.3 path for non-ASCII profile names.
    public static bool SamePath(string a, string b)
    {
        return !string.IsNullOrEmpty(a) && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }

    static void Shortcut(string folder, string exe, bool create, bool startup)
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

    public static void Install(string folder, string programs, string startup, bool autostart)
    {
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, "Luma.exe");
        if (File.Exists(target) && AssemblyName.GetAssemblyName(target).Name != "Luma")
            throw new IOException("Другой файл уже существует: " + target);
        string temp = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Luma.exe"))
            using (var output = File.Open(temp, FileMode.CreateNew, FileAccess.Write))
                input.CopyTo(output);
            if (File.Exists(target))
                File.Replace(temp, target, null);
            else
                File.Move(temp, target);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }

        Shortcut(programs, target, true, false);
        Shortcut(startup, target, autostart, true);
    }

    [STAThread]
    static int Main()
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Luma");
            string target = Path.Combine(folder, "Luma.exe");
            var answer = MessageBox.Show("Установить Luma для MSI MAG 245F X24 в папку\n" + folder + "\n\nЗапускать Luma при входе в Windows?\n\nДа — установить с автозапуском\nНет — установить без автозапуска\nОтмена — выйти", Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel)
                return 0;
            Install(folder, Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.Startup), answer == DialogResult.Yes);
            Process.Start(target);
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show("Установка не завершена. Закройте Luma через меню значка в трее и повторите попытку.\n\n" + e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
