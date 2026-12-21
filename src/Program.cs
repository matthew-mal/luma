using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

[assembly: AssemblyTitle("Luma")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyProduct("Luma")]
partial class Luma
{
    Forms.NotifyIcon tray;
    static EventWaitHandle wake;
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var app = new Application();
            var widget = new Luma();
            bool silent = args.Contains("--tray");
            bool first;
            const string key = @"Local\LumaMSI3BC8Wake";
            wake = new EventWaitHandle(false, EventResetMode.AutoReset, key, out first);
            if (!first)
            {
                if (!silent)
                    wake.Set();
                return 0;
            }

            widget.Setup();
            widget.tray = new Forms.NotifyIcon
            {
                Icon = Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text = "Luma · MSI MAG 245F X24",
                Visible = true
            };
            widget.tray.MouseClick += (s, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left)
                {
                    if (widget.win.IsVisible)
                        widget.win.Hide();
                    else
                        widget.Reopen();
                }
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Открыть Luma", null, delegate
            {
                widget.Reopen();
            });
            menu.Items.Add("Выход", null, delegate
            {
                app.Shutdown();
            });
            widget.tray.ContextMenuStrip = menu;
            app.Exit += delegate
            {
                widget.CancelOnExit();
                widget.tray.Visible = false;
                widget.tray.Dispose();
                menu.Dispose();
            };
            ThreadPool.RegisterWaitForSingleObject(wake, (o, t) => app.Dispatcher.BeginInvoke(new Action(widget.Reopen)), null, -1, false);
            app.Startup += delegate
            {
                if (!silent)
                    widget.Reopen();
            };
            return app.Run();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Luma", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
