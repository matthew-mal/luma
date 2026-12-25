using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Luma Setup")]
[assembly: AssemblyVersion("1.9.0.0")]
static class Setup
{
    const string Title = "Установка Luma";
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

        Shortcuts.Shortcut(programs, target, true, false);
        Shortcuts.Shortcut(startup, target, autostart, true);
    }

    [STAThread]
    static int Main()
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Luma");
            string target = Path.Combine(folder, "Luma.exe");
            var answer = MessageBox.Show("Установить Luma для управления мониторами в папку\n" + folder + "\n\nЗапускать Luma при входе в Windows?\n\nДа — установить с автозапуском\nНет — установить без автозапуска\nОтмена — выйти", Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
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
