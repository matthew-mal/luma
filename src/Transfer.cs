using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Luma
{
    string BackupFile(string kind)
    {
        return Path.Combine(Path.GetDirectoryName(configPath), "settings." + kind + ".xml");
    }

    void Backup(string kind)
    {
        if (File.Exists(configPath)) File.Copy(configPath, BackupFile(kind), true);
        else preferences.Save(BackupFile(kind), monitors);
    }

    void BackupLegacy()
    {
        // The 1.4 updater cannot create a copy, so capture its config before the first migration.
        try
        {
            if (File.Exists(configPath) && !File.Exists(BackupFile("update")) &&
                !File.ReadAllText(configPath).Contains("<automation"))
                File.Copy(configPath, BackupFile("update"), false);
        }
        catch (Exception) { }
    }

    void LoadEditors(Preferences options)
    {
        Get<TextBox>("ScreenAlias").Text = monitors.Alias;
        BeginLook(options);
        ShowGeneral(options);
        ShowPanelOptions(options);
        drafts = options.Profiles.ConvertAll(p => p.Copy());
        EditProfile(drafts.Count == 0 ? null : drafts[0]);
        LoadScheduleEditor(options.Plan);
        LoadRules(options);
        LoadIdle(options.Extra);
        LoadExtras(options.Extra);
        LoadStudio(options.Tools);
        LoadSmart(options.Smart);
        LoadNext(options);
        EndLook();
    }

    void ShowBackups()
    {
        foreach (var kind in new[] { "update", "previous" })
        {
            var button = Get<Button>(kind == "update" ? "RestoreUpdate" : "RestorePrevious");
            string file = BackupFile(kind);
            button.IsEnabled = File.Exists(file);
            button.Content = (kind == "update" ? "До обновления" : "До сохранения") +
                (button.IsEnabled ? "  ·  " + File.GetLastWriteTime(file).ToString("dd.MM.yy HH:mm") : "  ·  нет копии");
        }
    }

    void ImportFile(string path)
    {
        try
        {
            bool local = path == BackupFile("update") || path == BackupFile("previous");
            var options = Preferences.Import(path, local ? monitors.Id : null);
            LoadEditors(options);
            Notice("Настройки загружены. Проверьте их и нажмите «Сохранить».");
        }
        catch (Exception) { Notice("Не удалось прочитать файл настроек Luma. Проверьте формат XML."); }
    }

    void SetupTransfer()
    {
        On("FilesTab", () => OpenTab("Files"));
        On("RestoreUpdate", () => ImportFile(BackupFile("update")));
        On("RestorePrevious", () => ImportFile(BackupFile("previous")));
        On("Import", delegate
        {
            var dialog = new OpenFileDialog { Filter = "Настройки Luma|*.xml" };
            if (dialog.ShowDialog(settings) == true) ImportFile(dialog.FileName);
        });
        On("Export", delegate
        {
            var dialog = new SaveFileDialog { FileName = "Luma-" + DateTime.Today.ToString("yyyy-MM-dd") + ".xml",
                Filter = "Настройки Luma|*.xml", OverwritePrompt = true };
            if (dialog.ShowDialog(settings) != true) return;
            try
            {
                preferences.Save(dialog.FileName);
                Notice("Настройки экспортированы.");
            }
            catch (Exception) { Notice("Не удалось сохранить файл. Выберите другую папку."); }
        });
    }
}
