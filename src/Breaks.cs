using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    Window restWindow;
    TextBlock restHint;
    int focusedSeconds;
    DateTime restingUntil, snooze, nextExclusionCheck;
    bool breakPreview, checkingExceptions, excluded;
    string lastExceptions;

    async void CheckExceptions(string names, DateTime now)
    {
        if (lastExceptions != names) { lastExceptions = names; excluded = names.Length != 0; nextExclusionCheck = DateTime.MinValue; }
        if (names == "" || checkingExceptions || now < nextExclusionCheck) return;
        checkingExceptions = true;
        try
        {
            var apps = await Task.Run(() => AppObservation.Read());
            if (names == lastExceptions) excluded = apps.Running.Any(name => Comfort.Contains(names,name));
        }
        catch (Exception) { excluded = true; }
        finally { checkingExceptions = false; nextExclusionCheck = now.AddSeconds(5); }
    }

    internal static int AdvanceFocus(int seconds, uint idle, bool skip, int restMinutes)
    {
        if (idle >= restMinutes * 60) return 0;
        return skip || idle >= 60 ? seconds : seconds+1;
    }

    void TickBreak(DateTime now)
    {
        if (restWindow != null)
        {
            if (restingUntil != DateTime.MinValue)
            {
                if (now >= restingUntil) { if (preferences.Tools.Stats) CurrentHour(now).Finished++; CloseBreak(); return; }
                restHint.Text = "Осталось " + (restingUntil-now).ToString(@"mm\:ss");
            }
            return;
        }
        var s = preferences.Tools;
        if (!(LiveScene==null ? s.Breaks : LiveScene.Rest) || editing || now < snooze || trial != 0) return;
        CheckExceptions(s.Except,now);
        bool skip = MovieActive || excluded || s.SkipFull && AppObservation.IsFull();
        uint idle = InactiveSeconds();
        focusedSeconds = AdvanceFocus(focusedSeconds,idle,skip,s.Rest);
        if (!skip && idle < 60 && focusedSeconds >= s.Work * 60) ShowBreak(false);
    }

    void CloseBreak()
    {
        var old = restWindow;
        restWindow = null;
        breakPreview = false;
        restingUntil = DateTime.MinValue;
        if (old != null) old.Close();
    }

    void ShowBreak(bool preview)
    {
        if (restWindow != null || closing || installing) return;
        breakPreview = preview;
        int minutes = preview ? Value("RestTime") : preferences.Tools.Rest;
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "Время передохнуть", FontWeight = FontWeights.SemiBold,
            FontSize = 19, Foreground = Paint("#F6F7FC") });
        restHint = new TextBlock { Text = "Отдохните от экрана · " + minutes + " мин", Foreground = Paint("#BBC6DA"),
            Margin = new Thickness(0,7,0,14), FontSize = 14 };
        body.Children.Add(restHint);
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        body.Children.Add(buttons);
        buttons.Children.Add(Tile("Отдохнуть",true,delegate
        {
            if (preview) { CloseBreak(); return; }
            focusedSeconds = 0;
            if (preferences.Tools.Stats) CurrentHour(DateTime.Now).Rested++;
            restingUntil = DateTime.Now.AddMinutes(minutes);
            buttons.Children.Clear();
            buttons.Children.Add(Tile("Завершить отдых",false,CloseBreak));
            TickBreak(DateTime.Now);
        }));
        buttons.Children.Add(Tile("Через 10 мин",false,delegate
        {
            if (!preview && preferences.Tools.Stats) CurrentHour(DateTime.Now).Skipped++;
            if (!preview) snooze = DateTime.Now.AddMinutes(10);
            CloseBreak();
        }));
        var area = SelectedArea();
        restWindow = new Window { Width = 336, Height = 146, Topmost = true, ShowActivated = false,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
            Left = area.Right-354, Top = area.Bottom-166,
            Content = new Border { Background = Paint("#191D26"), BorderBrush = Paint("#454C5D"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(17), Padding = new Thickness(20), Child = body }};
        restWindow.Resources.MergedDictionaries.Add(win.Resources);
        restWindow.Closed += delegate { restWindow = null; breakPreview = false; restingUntil = DateTime.MinValue; };
        restWindow.Show();
        FadeIn(body);
    }
}
