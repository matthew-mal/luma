using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

partial class Luma
{
    Forms.NotifyIcon tray = null;
    readonly DispatcherTimer updateTimer = new DispatcherTimer();
    Forms.ToolStripItem updateItem;
    Button updateButton;
    Version available;
    bool checking, installing;

    void SetupUpdates(Forms.ContextMenuStrip menu)
    {
        updateButton = Get<Button>("Update");
        updateItem = menu.Items.Add("Проверить обновления", null, delegate { UpdateClick(); });
        menu.Items.Add("Что нового", null, delegate
        {
            if (editing || installing || trial != 0) return;
            Reopen();
            ShowChanges(available ?? Releases.Installed);
            var changes = Get<Expander>("Changes");
            changes.IsExpanded = true;
            changes.BringIntoView();
        });
        On("Update", UpdateClick);
        updateTimer.Tick += delegate { CheckUpdates(false); };
        RenderUpdates(null);
    }

    void RenderUpdates(string message)
    {
        bool enabled = !checking && !installing;
        string label = "Обновить до " + (available == null ? "" : available.ToString(3));
        string version = "Luma " + Releases.Installed.ToString(3);
        updateButton.IsEnabled = updateItem.Enabled = enabled;
        updateButton.Content = installing ? "Обновление…" : checking ? "Проверка…" :
            available == null ? version + "  ↻" : label;
        updateButton.Background = Paint(available == null ? "#2B303B" : "#AFC4FF");
        updateButton.Foreground = Paint(available == null ? "#BDD0FF" : "#142449");
        updateButton.ToolTip = message ?? (available == null ? "Проверить обновления на GitHub" : "Установить и перезапустить Luma");
        updateItem.Text = !enabled || available != null ? updateButton.Content.ToString() : "Проверить обновления";
        UpdateIcon();
        if (CurrentLook.Mode == 1) ShowSection("Footer", available != null);
    }

    async void ShowChanges(Version version)
    {
        var panel = Get<Expander>("Changes");
        panel.Tag = version;
        panel.Visibility = version == null ? Visibility.Collapsed : Visibility.Visible;
        if (version == null) return;
        panel.Header = "Что нового в " + version.ToString(3);
        var block = Get<TextBlock>("ReleaseText");
        block.Text = "Загрузка описания…";
        string notes;
        try { notes = await Releases.Notes(version); }
        catch (Exception) { notes = "Не удалось получить описание с GitHub. Повторите попытку позже."; }
        if (version.Equals(panel.Tag)) block.Text = notes;
    }

    void UpdateMessage(string text)
    {
        var block = Get<TextBlock>("UpdateError");
        block.Text = text ?? "";
        block.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    void UpdateClick()
    {
        if (checking || installing) return;
        if (available == null) CheckUpdates(true);
        else InstallUpdate();
    }

    async void CheckUpdates(bool manual)
    {
        if (checking || installing) return;
        updateTimer.Stop();
        checking = true;
        if (editing && activeTab == "Versions") ShowVersions();
        RenderUpdates(null);
        string message = null;
        bool success = false;
        try
        {
            bool beta=preferences.Smart.Beta;
            Version latest = await Releases.Latest(beta);
            if(beta!=preferences.Smart.Beta) return;
            bool notify = latest > Releases.Installed && latest != available && latest != skipped;
            available = latest > Releases.Installed && (manual || latest != skipped) ? latest : null;
            if (available != null || !Get<Expander>("Changes").IsExpanded) ShowChanges(available);
            success = true;
            UpdateMessage(null);
            if (notify && !win.IsVisible && tray != null && !Quiet)
                tray.ShowBalloonTip(5000, "Доступна Luma " + latest.ToString(3),
                    "Откройте виджет или меню значка, чтобы обновиться.", Forms.ToolTipIcon.Info);
            if (latest > Releases.Installed && latest == skipped && !manual) message = "Выпуск пропущен";
            else if (available == null) message = "Установлена последняя версия Luma";
        }
        catch (Exception)
        {
            message = "GitHub недоступен. Повторите проверку позже.";
        }
        finally
        {
            checking = false;
            RenderUpdates(message);
            ScheduleChecks(success);
            if (editing && activeTab == "Versions") ShowVersions();
        }
        if (manual && editing) Notice(message ?? "Обновление доступно на главной панели.");
        else if (manual && message != null)
        {
            if (win.IsVisible) UpdateMessage(message);
            else if (tray != null) tray.ShowBalloonTip(4000, "Luma", message, Forms.ToolTipIcon.Info);
        }
    }

    async void InstallUpdate()
    {
        if (editing)
        {
            Notice("Сохраните или отмените настройки перед обновлением.");
            return;
        }
        if (busy || pending.Count != 0 || brightnessDelta != 0 || trial != 0)
        {
            win.Show();
            win.Activate();
            UpdateMessage("Сначала завершите изменение настроек монитора.");
            return;
        }
        installing = true;
        updateTimer.Stop();
        while (backgroundBusy) await Task.Delay(60);
        SaveUsage();
        ClosePicker();
        RenderUpdates(null);
        UpdateMessage(null);
        Enable(false);
        try
        {
            Version target = available;
            byte[] data = await Releases.Download(target);
            bool hidden = !win.IsVisible;
            Backup("update");
            SaveSample();
            SaveResources();
            if (beforeIdle >= 0) await RestoreIdle();
            if (temporary != null) await ReleaseTemporary();
            RestorePolicy();
            DrawShades(DateTime.Now);
            if (keys != null) keys.ReleaseForUpdate();
            await Task.Run(() => UpdateInstaller.Install(data, target, hidden));
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            installing = false;
            if (keys != null) RegisterKeys();
            Enable(true);
            RenderUpdates(null);
            ScheduleChecks(false);
            if (!win.IsVisible) win.Show();
            UpdateMessage(ex is InvalidDataException ? ex.Message :
                "Обновление не завершено. Проверьте подключение к GitHub и доступ к папке Luma.");
        }
    }
}
