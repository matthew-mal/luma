using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml.Linq;

sealed class Profile
{
    public const int Limit = 8;
    public string Name;
    public int Glyph, Tint;
    public int Brightness = -1, Color, Hz, Key;
    internal int HardwareContrast = -1;

    public Scene Scene;
    public Profile Copy()
    {
        var p=(Profile)MemberwiseClone();
        if (Scene!=null) p.Scene=global::Scene.Read(Scene.Xml());
        return p;
    }

    public XElement ToXml()
    {
        return new XElement("profile", new XAttribute("name", Name), new XAttribute("brightness", Brightness),
            new XAttribute("color", Color), new XAttribute("hz", Hz), new XAttribute("key", Key),
            Glyph==0?null:new XAttribute("glyph",Glyph),Tint==0?null:new XAttribute("tint",Tint),Scene==null?null:Scene.Xml());
    }

    public static Profile Read(XElement node)
    {
        int b, c, hz, key;
        string name = ((string)node.Attribute("name") ?? "").Trim();
        if (name.Length == 0 || name.Length > 20 ||
            !int.TryParse((string)node.Attribute("brightness"), out b) || b < -1 || b > 100 ||
            !int.TryParse((string)node.Attribute("color"), out c) || !new[] { 0, 4, 5, 8, 11 }.Contains(c) ||
            !int.TryParse((string)node.Attribute("hz"), out hz) || hz < 0 ||
            !int.TryParse((string)node.Attribute("key"), out key) || key != 0 && !Hotkeys.Valid(key) ||
            b < 0 && c == 0 && hz == 0) return null;
        return new Profile { Name = name, Brightness = b, Color = c, Hz = hz, Key = key, Glyph=Preferences.Number(node,"glyph",0,5,0),Tint=Preferences.Number(node,"tint",0,4,0),Scene=global::Scene.Read(node.Element("scene")) };
    }
}

partial class Luma
{
    List<Profile> drafts = new List<Profile>();
    Profile draft;
    bool readingProfile;
    readonly int[] profileColors = { 0, 4, 5, 8, 11 };

    void SetupProfiles()
    {
        On("ProfileTab", () => OpenTab("Profile"));
        On("EditProfiles", delegate { ToggleSettings(); if (editing) OpenTab("Profile"); });
        On("AddProfile", delegate
        {
            if (drafts.Count == Profile.Limit) return;
            int n = 1;
            while (drafts.Any(p => p.Name == "Профиль " + n)) n++;
            var item = new Profile { Name = "Профиль " + n };
            SnapshotProfile(item);
            drafts.Add(item);
            EditProfile(item);
        });
        On("RemoveProfile", delegate { drafts.Remove(draft); EditProfile(drafts.FirstOrDefault()); });
        On("ReadProfile", delegate { SnapshotProfile(draft); EditProfile(draft); });
        On("ProfileKey", () => Capture("ProfileKey"));
        On("ClearProfileKey", delegate { draft.Key = 0; Capture(null); });
        Get<TextBox>("ProfileName").TextChanged += delegate
        {
            if (readingProfile || draft == null) return;
            draft.Name = Get<TextBox>("ProfileName").Text;
            ProfileChoices();
        };
        var brightness = Get<Slider>("ProfileLevel");
        brightness.ValueChanged += delegate { SetProfileLight(); };
        Get<CheckBox>("IncludeLight").Checked += delegate { SetProfileLight(); };
        Get<CheckBox>("IncludeLight").Unchecked += delegate { SetProfileLight(); };
    }

    void SnapshotProfile(Profile item)
    {
        item.Brightness = Get<TextBlock>("LightValue").Text.EndsWith("%") ? (int)light.Value : -1;
        item.Color = colors.ContainsKey(color) ? color : 0;
        item.Hz = rates == null ? 0 : rates.Current;
    }

    void SetProfileLight()
    {
        var slider = Get<Slider>("ProfileLevel");
        slider.IsEnabled = Get<CheckBox>("IncludeLight").IsChecked == true;
        if (!readingProfile && draft != null) draft.Brightness = slider.IsEnabled ? (int)slider.Value : -1;
    }

    Button Tile(string title, bool selected, Action action)
    {
        var label = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis };
        var b = new Button { Content = label, FontSize = 13, Height = 31, Margin = new Thickness(3),
            ToolTip = title, Background = Paint(selected ? "#364662" : "#2B303B"),
            Foreground = Paint(selected ? "#C8DAFF" : "#E1E5EF") };
        b.Click += delegate { action(); };
        return b;
    }

    void ProfileChoices()
    {
        var list = Get<UniformGrid>("ProfileChoices");
        list.Children.Clear();
        foreach (var item in drafts)
            list.Children.Add(DragProfile(item));
        Get<Button>("AddProfile").IsEnabled = drafts.Count < Profile.Limit;
    }

    void EditProfile(Profile item)
    {
        draft = item;
        Capture(null);
        ProfileChoices();
        Get<StackPanel>("ProfileEditor").Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        if (item == null) return;
        readingProfile = true;
        Get<TextBox>("ProfileName").Text = item.Name;
        Get<CheckBox>("IncludeLight").IsChecked = item.Brightness >= 0;
        Get<Slider>("ProfileLevel").Value = item.Brightness >= 0 ? item.Brightness : light.Value;
        SetProfileLight();
        ShowScene(item.Scene);
        RenderSymbols();
        readingProfile = false;
        ProfileOptions();
    }

    void ProfileOptions()
    {
        var modes = Get<UniformGrid>("ProfileColors");
        modes.Children.Clear();
        foreach (int c in profileColors.Where(x => ExtendedControls || x == 0))
            modes.Children.Add(Tile(c == 0 ? "Пропуск" : colors[c].Content.ToString(),
                c == draft.Color, delegate { draft.Color = c; ProfileOptions(); }));
        var ratesGrid = Get<UniformGrid>("ProfileRates");
        ratesGrid.Children.Clear();
        var values = new List<int> { 0 };
        if (rates != null) values.AddRange(rates.Options.Reverse());
        foreach (int hz in values)
            ratesGrid.Children.Add(Tile(hz == 0 ? "Пропуск" : hz + " Гц",
                hz == draft.Hz, delegate { draft.Hz = hz; ProfileOptions(); }));
        if (!values.Contains(draft.Hz))
            ratesGrid.Children.Add(new TextBlock { Text = draft.Hz + " Гц нет", Foreground = Paint("#FFD18A") });
    }

    bool ReadProfiles(Preferences options)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var chords = new HashSet<int>();
        if (options.KeysEnabled) { chords.Add(options.Brighter); chords.Add(options.Dimmer); }
        foreach (var item in drafts)
        {
            string problem = !names.Add(item.Name.Trim()) || item.Name.Trim().Length == 0 ? "Задайте уникальное имя профиля." :
                item.Brightness < 0 && item.Color == 0 && item.Hz == 0 ? "Выберите хотя бы один параметр." :
                item.Key != 0 && !chords.Add(item.Key) ? "Это сочетание уже используется в Luma." : null;
            if (problem != null)
            {
                OpenTab("Profile");
                EditProfile(item);
                Notice(problem);
                Get<ScrollViewer>("PreferencesPage").ScrollToBottom();
                return false;
            }
            var saved = item.Copy();
            saved.Name = saved.Name.Trim();
            options.Profiles.Add(saved);
        }
        return true;
    }

    void RenderProfiles()
    {
        var grid = Get<UniformGrid>("ProfileButtons");
        grid.Children.Clear();
        for (int i = 0; i < preferences.Profiles.Count; i++)
        {
            int index = i;
            Profile p = preferences.Profiles[i];
            var button = ProfileTile(p,false,()=>ApplyProfile(index));
            button.MouseRightButtonUp += (sender,e) => { e.Handled = true; TimedMenu(button, p); };
            var hints = new List<string>();
            if (p.Brightness >= 0) hints.Add(p.Brightness + "%");
            if (p.Color > 0) hints.Add(colors[p.Color].Content.ToString());
            if (p.Hz > 0) hints.Add(p.Hz + " Гц");
            if (p.Key != 0) hints.Add(Hotkeys.Describe(p.Key));
            hints.Add("ПКМ — на время");
            button.ToolTip = p.Name + "  ·  " + string.Join("  ·  ", hints);
            grid.Children.Add(button);
        }
    }

    async void ApplyProfile(int index)
    {
        if (editing || installing || trial != 0 || busy || pending.Count != 0 || brightnessDelta != 0 ||
            index < 0 || index >= preferences.Profiles.Count) return;
        var item = preferences.Profiles[index];
        if (!ExtendedControls && item.Brightness < 0 && item.Hz == 0)
        {
            Status("Профиль пропущен", "Для этого экрана выберите яркость или частоту.");
            return;
        }
        ClosePicker();
        if (item.Scene != null)
        {
            if (hold != null && activeOverride != null && activeOverride.Name==item.Name) DismissRule();
            else StartHold(item,new Hold { Until=DateTime.MaxValue });
            return;
        }
        if (temporary != null)
        {
            var previous = activeRule;
            if (!await SwitchMode(null, null, false)) return;
            ignoredRule = previous;
        }
        if (item.Hz != 0 && !LockedRate)
        {
            busy = true;
            Enable(false);
            Get<Button>("Settings").IsEnabled = false;
            try
            {
                rates = await Task.Run(() => { using (var panel = new Panel(selectedMonitor)) return new Rates(panel); });
                ShowRates();
            }
            catch (Exception) { rates = null; ShowRates(); }
            finally
            {
                busy = false;
                Enable(true);
                Get<Button>("Settings").IsEnabled = true;
            }
            if (editing || installing || pending.Count != 0 || brightnessDelta != 0) return;
            if (rates == null || !rates.Options.Contains(item.Hz))
            {
                ScheduleReconnect();
                win.Show();
                Status("Профиль не применён", item.Hz + " Гц недоступно. Измените частоту в профиле.");
                return;
            }
            if (item.Hz != rates.Current)
            {
                win.Show();
                Position();
                BeginRate(item.Hz, item);
                return;
            }
        }
        QueueProfile(item);
    }

    void QueueProfile(Profile item)
    {
        if (item.Color != 0 && ExtendedControls) Queue(Panel.ColorPreset, item.Color);
        if (item.Brightness >= 0) Queue(Panel.Brightness, item.Brightness);
        if (pending.Count == 0) { Status(Connected()); ConfirmManual(item); }
        else queuedProfile = item;
    }

    void ConfirmManual(Profile item)
    {
        RecordScene(item);
        manualProfile = item;
        RenderMode();
        if (preferences.NotifyProfiles) NotifyMode(item.Name, Reason() + ModeDetails(item));
    }
}
