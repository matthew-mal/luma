using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("Luma")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyProduct("Luma")]
partial class Luma
{
    static EventWaitHandle wake;
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.SystemDefault;
            var app = new Application();
            var widget = new Luma();
            bool silent = args.Contains("--tray");
            bool first;
            const string key = @"Local\LumaMSI3BC8Wake";
            wake = new EventWaitHandle(false, EventResetMode.AutoReset, key, out first);
            string token;
            var ready = UpdateInstaller.Incoming(args, out token);
            if (!first && ready == null)
            {
                if (!silent)
                    wake.Set();
                return 0;
            }

            widget.PrepareBoot(args.Contains("--safe"));
            widget.Setup();
            widget.win.Closing += (s, e) =>
            {
                if (widget.closing || widget.installing) return;
                e.Cancel = true;
                widget.HidePanel();
            };
            widget.tray = new Forms.NotifyIcon
            {
                Icon = Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text = "Luma",
                Visible = true
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Открыть Luma", null, delegate
            {
                widget.Reopen();
            });
            menu.Items.Add("Настройки", null, delegate
            {
                widget.Reopen();
                if (!widget.editing) widget.ToggleSettings();
            });
            widget.SetupTray(menu);
            widget.SetupUpdates(menu);
            menu.Items.Add("Выход", null, delegate
            {
                if (!widget.installing) widget.ExitWidget(app);
            });
            app.Exit += delegate
            {
                widget.ClearBoot();
                widget.StopStudio();
                widget.StopDesktop();
                widget.CancelOnExit();
                widget.scheduleTimer.Stop();
                if (widget.keys != null) widget.keys.Dispose();
                widget.tray.Visible = false;
                widget.tray.Dispose();
                widget.DisposeIcons();
                menu.Dispose();
            };
            ThreadPool.RegisterWaitForSingleObject(wake, (o, t) => app.Dispatcher.BeginInvoke(new Action(widget.Reopen)), null, -1, false);
            app.Startup += delegate
            {
                widget.InitializeSettings();
                widget.RestartSchedule();
                if (!silent)
                    widget.Reopen();
                widget.StartDesktop();
                widget.StartStudio(token);
                if (widget.safeMode) widget.tray.ShowBalloonTip(5000,"Luma · безопасный режим",
                    "Автоматизация приостановлена. Откройте настройки → Состояние.",Forms.ToolTipIcon.Info);
                if (ready != null)
                {
                    ready.Set();
                    ready.Dispose();
                    widget.RememberUpgrade(token);
                }
                widget.RecordLaunch();
                if (widget.preferences.Extra.Hours > 0) widget.CheckUpdates(false);
            };
            return app.Run();
        }
        catch (Exception ex)
        {
            if (!args.Contains("--handoff"))
                MessageBox.Show(ex.Message, "Luma", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
