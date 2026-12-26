using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    int intervalDraft;
    Version skipped, rollback;
    string LocalFile(string name) { return Path.Combine(Path.GetDirectoryName(configPath), name + ".txt"); }
    static readonly int[] intervalHours = { 1, 6, 12, 24, 168, 0 };

    void UpdateIntervals(int hours)
    {
        intervalDraft = hours;
        Choices("Intervals", new[] { "Час", "6 часов", "12 часов", "Сутки", "Неделя", "Вручную" },
            Array.IndexOf(intervalHours, hours), i => UpdateIntervals(intervalHours[i]));
    }

    void ScheduleChecks(bool success)
    {
        updateTimer.Stop();
        if (preferences.Extra.Hours == 0 || checking || installing || updateButton == null) return;
        updateTimer.Interval = TimeSpan.FromHours(success ? preferences.Extra.Hours : 1);
        updateTimer.Start();
    }

    void SetupVersions()
    {
        On("CheckNow", () => CheckUpdates(true));
        On("SkipRelease", delegate
        {
            if (checking || installing) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(configPath));
                var target = available == skipped ? null : available;
                File.WriteAllText(LocalFile("skip"), target == null ? "" : target.ToString());
                skipped = target;
                if (target != null) { available = null; ShowChanges(null); }
                if (updateButton != null) RenderUpdates(null);
                ShowVersions();
            }
            catch (Exception) { Notice("Не удалось сохранить выбор."); }
        });
        On("Rollback", Rollback);
    }

    void ShowVersions()
    {
        Get<TextBlock>("VersionInfo").Text = "Luma " + Releases.Installed.ToString(3) +
            (checking ? "   ·   Проверка…" : available != null ? "   ·   Доступна " + available.ToString(3) :
            skipped != null ? "   ·   Пропущена " + skipped.ToString(3) : "");
        var skip = Get<Button>("SkipRelease");
        skip.IsEnabled = !checking && (available != null || skipped != null);
        skip.Content = available == null || skipped == available ? "Снять пропуск" : "Пропустить " + available.ToString(3);
        Get<Button>("CheckNow").IsEnabled = !checking && updateButton != null;
        var back = Get<Button>("Rollback");
        rollback = new PreviousBuild(exePath).Available();
        back.IsEnabled = !checking && rollback != null;
        back.Content = rollback == null ? "Нет проверенной копии" : "Вернуться к Luma " + rollback.ToString(3);
        var slots=Get<StackPanel>("OlderSlots");
        slots.Children.Clear();
        for(int i=1;i<=2;i++)
        {
            var copy=new PreviousBuild(exePath,i);
            var version=copy.Available();
            if(version!=null && version!=rollback) slots.Children.Add(Tile("Вернуться к Luma "+version.ToString(3),false,()=>RestoreSlot(copy,version)));
        }
        string history = "Здесь появятся следующие установки.";
        try { if (File.Exists(LocalFile("versions"))) history = string.Join("\n", File.ReadAllLines(LocalFile("versions")).Reverse()); }
        catch (Exception) { history = "История недоступна."; }
        Get<TextBlock>("VersionLog").Text = history;
    }

    void RecordLaunch()
    {
        try
        {
            if (File.Exists(LocalFile("skip"))) Version.TryParse(File.ReadAllText(LocalFile("skip")), out skipped);
            if (skipped != null && (skipped <= Releases.Installed || skipped.Build < 0)) skipped = null;
            RecordVersion(Releases.Installed);
        }
        catch (Exception) { LogEvent("Не удалось прочитать историю версий"); }
    }

    void RecordVersion(Version v)
    {
        string path = LocalFile("versions");
        string[] lines = File.Exists(path) ? File.ReadAllLines(path) : new string[0];
        string label = "   ·   Luma " + v.ToString(3);
        if (lines.Length != 0 && lines.Last().EndsWith(label, StringComparison.Ordinal)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllLines(path, lines.Skip(Math.Max(0, lines.Length-49)).Concat(new[] { DateTime.Now.ToString("dd.MM.yyyy HH:mm") + label }));
    }

    void RememberUpgrade(string token)
    {
        string backup = exePath + "." + token + ".bak";
        try
        {
            Version old = PreviousBuild.Inspect(backup);
            if (old < Releases.Installed)
            {
                PreviousBuild.Rotate(exePath);
                new PreviousBuild(exePath).Capture(backup, BackupFile("update"));
                RecordVersion(old);
            }
            UpdateInstaller.RemoveBackup(token);
            string title = old < Releases.Installed ? "Luma обновлена до " : "Восстановлена Luma ";
            string notes = Get<TextBlock>("LocalNotes").Text;
            if (tray != null && !Quiet)
                tray.ShowBalloonTip(7000, title + Releases.Installed.ToString(3),
                    string.Join("\n", notes.Split('\n').Where(x => x.StartsWith("•")).Take(3)) +
                    "\nПолный список в меню «Что нового».", System.Windows.Forms.ToolTipIcon.Info);
            if (win.IsVisible && preferences.Look.Mode == 0)
            {
                ShowChanges(Releases.Installed);
                Get<Expander>("Changes").IsExpanded = true;
            }
        }
        catch (Exception) { LogEvent("Не удалось сохранить предыдущую сборку"); }
    }

    void Rollback() { RestoreSlot(new PreviousBuild(exePath),rollback); }

    async void RestoreSlot(PreviousBuild source,Version target)
    {
        if (target == null || checking || installing || busy || trial != 0 || closing) return;
        if (MessageBox.Show(settings, "Вернуть Luma " + target.ToString(3) +
            " и настройки до обновления? Несохранённые изменения будут отменены.", "Luma",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (checking || busy || trial != 0 || pending.Count != 0 || brightnessDelta != 0) return;
        installing = true;
        updateTimer.Stop();
        while (backgroundBusy) await Task.Delay(60);
        SaveUsage();
        try
        {
            byte[] data, xml;
            if (source.Read(out data, out xml) != target || target >= Releases.Installed)
                throw new InvalidDataException();
            CloseSettings();
            DrawShades(DateTime.Now);
            if (keys != null) keys.ReleaseForUpdate();
            if (beforeIdle >= 0) await RestoreIdle();
            if (temporary != null) await ReleaseTemporary();
            RestorePolicy();
            Enable(false);
            await Task.Run(() => PreviousBuild.Restore(configPath, xml, () => UpdateInstaller.Install(data, target, false, true)));
            try { RecordVersion(target); } catch (Exception) { }
            Application.Current.Shutdown();
        }
        catch (Exception)
        {
            installing = false;
            if (keys != null && !editing) RegisterKeys();
            Enable(true);
            ScheduleChecks(true);
            MessageBox.Show("Не удалось выполнить откат. Проверьте копию и права записи.", "Luma");
        }
    }
}
