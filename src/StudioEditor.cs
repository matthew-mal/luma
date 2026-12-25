using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Luma
{
    int groupDraft, ringChord;
    string[] actionsDraft;
    Profile movieDraft;
    bool Checked(string id) { return Get<CheckBox>(id).IsChecked == true; }
    int Value(string id) { return (int)Get<Slider>(id).Value; }
    string Field(string id) { return Get<TextBox>(id).Text.Trim(); }

    void SetupStudio()
    {
        On("OpenHardware", delegate { OpenTab("Health"); Get<Expander>("Advanced").IsExpanded = true; });
        On("Identify", Identify);
        On("RingKey", () => Capture("RingKey"));
        On("ClearDark", Emergency);
        On("TestRing", () => OpenRing(true));
        On("DemoBreak", () => ShowBreak(true));
        On("ClearUsage", ClearUsage);
        On("AddPlayer", () => AddProcess("VideoPlayers"));
        On("PickRest", () => AddProcess("RestExcept"));
        Get<Slider>("GroupLight").ValueChanged += delegate { SetGroupLight(); };
        groupTimer.Tick += delegate { SendGroup(); };
        SetupHardware();
    }

    void AddProcess(string field)
    {
        var box = Get<TextBox>(field);
        Processes(box, name => box.Text = (box.Text == "" ? "" : box.Text + ", ") + name + ".exe");
    }

    void PickGroup(int index)
    {
        groupDraft = index;
        Choices("GroupChoice", new[] { "Выключено", "Все", "Группа 1", "Группа 2", "Группа 3", "Группа 4" }, index, PickGroup);
    }

    void CinemaChoices()
    {
        var group = Get<UniformGrid>("CinemaChoices");
        group.Children.Clear();
        if (!drafts.Contains(movieDraft)) movieDraft = null;
        group.Children.Add(Tile("Кино · 35%", movieDraft == null, delegate { movieDraft = null; CinemaChoices(); }));
        foreach (var item in drafts)
            group.Children.Add(Tile(item.Name, item == movieDraft, delegate { movieDraft = item; CinemaChoices(); }));
    }

    void RingChoices()
    {
        var list = Get<StackPanel>("RingSlots");
        list.Children.Clear();
        string[] labels = { "Сверху", "Справа вверху", "Справа внизу", "Снизу", "Слева внизу", "Слева вверху" };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var row = new DockPanel();
            row.Children.Add(new TextBlock { Text = labels[i], Width = 145, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button { Content = actionsDraft[i].TrimStart('@') + "  ▾", FontSize = 13, Margin = new Thickness(2) };
            button.Click += delegate
            {
                var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
                foreach (var action in Studio.Commands.Concat(drafts.Select(d => "@" + d.Name.Trim())))
                {
                    var item = new MenuItem { Header = action.StartsWith("@") ? "Профиль · " + action.Substring(1) : action };
                    item.Click += delegate { actionsDraft[index] = action; RingChoices(); };
                    menu.Items.Add(item);
                }
                menu.IsOpen = true;
            };
            row.Children.Add(button);
            list.Children.Add(row);
        }
    }

    void LoadStudio(Studio s, string page = null)
    {
        if (page == null || page == "Group")
        {
            PickGroup(s.Group);
            Get<Slider>("Bias").Value = s.Offset;
            Get<CheckBox>("FollowScreen").IsChecked = s.Follow;
            Get<CheckBox>("ParallelPlan").IsChecked = s.Background;
        }
        if (page == null || page == "Shade")
        {
            Get<CheckBox>("DarkNow").IsChecked = s.Dark;
            Get<CheckBox>("DarkNight").IsChecked = s.Night;
            Get<CheckBox>("DarkClock").IsChecked = s.Clock;
            Get<Slider>("Strength").Value = s.Shade;
            Get<TextBox>("DarkFrom").Text = Schedule.Format(s.Start);
            Get<TextBox>("DarkTo").Text = Schedule.Format(s.End);
        }
        if (page == null || page == "Radial")
        {
            Get<CheckBox>("UseRing").IsChecked = s.Ring;
            ringChord = s.Key;
            Get<Button>("RingKey").Content = Hotkeys.Describe(ringChord);
            actionsDraft = s.Actions.ToArray();
            RingChoices();
        }
        if (page == null || page == "Video")
        {
            movieDraft = drafts.Find(d => d.Name == s.VideoName);
            Get<CheckBox>("Cinema").IsChecked = s.Video;
            Get<CheckBox>("VideoWeb").IsChecked = s.Browsers;
            Get<TextBox>("VideoPlayers").Text = s.Players;
            Get<TextBox>("WebPlayers").Text = s.BrowserList;
            CinemaChoices();
        }
        if (page == null || page == "Break")
        {
            Get<CheckBox>("RestOn").IsChecked = s.Breaks;
            Get<CheckBox>("RestSkip").IsChecked = s.SkipFull;
            Get<Slider>("FocusTime").Value = s.Work;
            Get<Slider>("RestTime").Value = s.Rest;
            Get<TextBox>("RestExcept").Text = s.Except;
        }
        if (page == null || page == "Stats") Get<CheckBox>("Measure").IsChecked = s.Stats;
    }

    bool ReadStudio(Preferences o)
    {
        string page = "Shade";
        try
        {
            var s = o.Tools;
            s.Follow = Checked("FollowScreen"); s.Background = Checked("ParallelPlan");
            s.Group = groupDraft; s.Offset = Value("Bias");
            s.Dark = Checked("DarkNow"); s.Night = Checked("DarkNight"); s.Clock = Checked("DarkClock");
            s.Start = Schedule.Parse(Field("DarkFrom")); s.End = Schedule.Parse(Field("DarkTo"));
            if (s.Clock && s.Start == s.End) throw new ArgumentException("Укажите разное время начала и окончания.");
            s.Shade = Value("Strength");
            page = "Radial";
            s.Key = ringChord; s.Ring = Checked("UseRing");
            if (s.Ring && (s.Key == Hotkeys.Rescue || o.Profiles.Any(x => x.Key == s.Key) ||
                o.KeysEnabled && (s.Key == o.Brighter || s.Key == o.Dimmer)))
                throw new ArgumentException("Выберите свободное сочетание клавиш.");
            s.Actions = actionsDraft.Select(a => a.StartsWith("@") && !o.Profiles.Any(x => x.Name == a.Substring(1))
                ? "Профили" : a).ToArray();
            page = "Video";
            s.Video = Checked("Cinema"); s.Browsers = Checked("VideoWeb");
            s.VideoName = drafts.Contains(movieDraft) ? movieDraft.Name.Trim() : "";
            s.Players = Comfort.Names(Field("VideoPlayers")); s.BrowserList = Comfort.Names(Field("WebPlayers"));
            if (s.Video && s.Players == "" && (!s.Browsers || s.BrowserList == ""))
                throw new ArgumentException("Укажите хотя бы один плеер или браузер.");
            page = "Break";
            s.Breaks = Checked("RestOn"); s.SkipFull = Checked("RestSkip");
            s.Except = Comfort.Names(Field("RestExcept")); s.Work = Value("FocusTime"); s.Rest = Value("RestTime");
            s.Stats = Checked("Measure");
            return true;
        }
        catch (ArgumentException e) { OpenTab(page); Notice(e.Message); return false; }
    }
}
