using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

static class UpdateInstaller
{
    const string EventPrefix = @"Local\LumaReady-";
    static string Executable { get { return Assembly.GetExecutingAssembly().Location; } }

    // The new copy shares the single-instance event only during this handoff.
    public static EventWaitHandle Incoming(string[] args, out string token)
    {
        token = null;
        Guid id;
        EventWaitHandle ready;
        if (args.Length != 3 || args[0] != "--handoff" || !Guid.TryParseExact(args[1], "N", out id) ||
            !EventWaitHandle.TryOpenExisting(EventPrefix + args[1], out ready))
            return null;
        token = args[1];
        return ready;
    }

    public static async void RemoveBackup(string token)
    {
        string backup = Executable + "." + token + ".bak";
        for (int i = 0; i < 10; i++)
        {
            await Task.Delay(1500);
            try { File.Delete(backup); return; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { return; }
        }
    }

    public static void Install(byte[] data, Version expected, bool hidden, bool rollback = false)
    {
        string id = Guid.NewGuid().ToString("N");
        string target = Executable;
        string backup = target + "." + id + ".bak";
        string staged = target + "." + id + ".new";
        using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, EventPrefix + id))
        {
            try
            {
                using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    output.Write(data, 0, data.Length);
                var metadata = AssemblyName.GetAssemblyName(staged);
                if (metadata.Name != "Luma" || metadata.Version != expected ||
                    (rollback ? expected >= Releases.Installed : expected <= Releases.Installed))
                    throw new InvalidDataException("Версия файла не совпадает с релизом.");

                Swap(target, staged, backup, delegate
                {
                    var start = new ProcessStartInfo(target, "--handoff " + id + (hidden ? " --tray" : " --show"))
                    {
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(target)
                    };
                    using (var child = Process.Start(start))
                    {
                        for (int i = 0; i < 100; i++)
                        {
                            if (ready.WaitOne(150)) return;
                            if (child.HasExited) break;
                        }
                        if (!child.HasExited)
                        {
                            child.Kill();
                            child.WaitForExit(3000);
                        }
                        throw new IOException("Новая версия не запустилась.");
                    }
                });
            }
            finally
            {
                if (File.Exists(staged)) File.Delete(staged);
            }
        }
    }

    // Windows permits a running image to be renamed within its own directory.
    // The shortcut target never changes, including for a portable installation.
    internal static void Swap(string target, string staged, string backup, Action launch)
    {
        File.Move(target, backup);
        try
        {
            File.Move(staged, target);
            try { launch(); }
            catch
            {
                File.Move(target, staged);
                throw;
            }
        }
        catch
        {
            File.Move(backup, target);
            throw;
        }
    }
}
