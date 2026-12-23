using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using Forms = System.Windows.Forms;

partial class Luma
{
    public static void CheckAppearance(string root)
    {
        var w = new Luma(root);
        w.Setup();
        w.Apply(Panel.Brightness, 43);
        w.Apply(Panel.ColorPreset, 5);
        w.Enable(true);
        var original = w.win.Content;
        w.ToggleSettings();
        Expect(w.settings != w.win && w.Get<Viewbox>("Preview").Child == original, "separate live preview");
        w.Get<TextBox>("Search").Text = "палитра";
        Expect(w.activeTab == "Look" && w.Get<Button>("TrayTab").Visibility == Visibility.Collapsed, "settings search");
        w.Get<TextBox>("Search").Text = "";
        for (int i = 0; i < Appearance.Themes.Length; i++)
        {
            w.lookDraft.Theme = i;
            w.PreviewLook();
            var bg = ((SolidColorBrush)w.Paint("#191D26")).Color;
            var fg = ((SolidColorBrush)w.Paint("#F6F7FC")).Color;
            Expect(Contrast(bg, fg) > 4.5, "theme contrast");
        }
        foreach (var color in new[] { "#010101", "#FFFFFF", "#123456", "#BBBBBB" })
        {
            w.SetHex("Accent", color);
            Expect(Contrast(ColorOf(color), ((SolidColorBrush)w.Paint("#142449")).Color) >= 4.5, "custom contrast");
        }
        w.lookDraft.Mode = 2;
        w.PreviewLook();
        Expect(w.Get<Grid>("Mini").Visibility == Visibility.Visible &&
            w.Get<Slider>("MiniSlider").Value == 43 && w.Get<Grid>("Header").Visibility == Visibility.Collapsed, "mini mode");
        w.MoveSection(Preferences.Language, 0);
        w.CloseSettings();
        Expect(w.win.Content == original && w.preferences.Look.Theme == 0 &&
            w.preferences.Look.Order.SequenceEqual(Appearance.DefaultOrder) && w.Get<Grid>("Mini").Visibility == Visibility.Collapsed,
            "cancel theme and order");
        w.ToggleSettings();
        w.SetHex("Sun", "#ZZ1234");
        w.SaveSettings();
        Expect(w.editing && !File.Exists(w.configPath), "reject invalid HEX");
        w.SetHex("Sun", "#FFAA77");
        w.lookDraft.Bindings[1] = 9;
        w.SaveSettings();
        Expect(w.editing && w.activeTab == "Tray", "keep menu reachable");
        w.lookDraft.Bindings[2] = 1;
        w.lookDraft.Mode = 1;
        w.lookDraft.Theme = 5;
        w.lookDraft.Icon = 2;
        w.lookDraft.Anchor = 6;
        w.lookDraft.Left = 150;
        w.lookDraft.Top = 250;
        w.Get<Slider>("HideDelay").Value = 5;
        w.Get<Slider>("OpacityLevel").Value = 73;
        w.Get<CheckBox>("Animate").IsChecked = false;
        w.Get<CheckBox>("Snap").IsChecked = true;
        w.sections[Preferences.Language].IsChecked = false;
        w.MoveSection(Preferences.Brightness, 0);
        w.SaveSettings();
        Expect(!w.editing && w.Get<System.Windows.Controls.Primitives.UniformGrid>("CompactButtons").Visibility == Visibility.Visible,
            "compact mode");
        Expect(w.pending.Count == 0 && w.brightnessDelta == 0, "preview never writes to the panel");
        var imported = Preferences.Import(w.configPath);
        var a = imported.Look;
        Expect(a.Theme == 5 && a.Sun == "#FFAA77" && a.Mode == 1 && a.Icon == 2 && a.Bindings[2] == 1 &&
            a.Opacity == 73 && a.HideDelay == 5 && a.Anchor == 6 && a.Left == 150 && a.Top == 250 &&
            !a.Animate && a.Snap && a.Order[0] == Preferences.Brightness && !imported.Visible(Preferences.Language), "appearance XML");
        var xml = XElement.Load(w.configPath);
        xml.Element("appearance").SetAttributeValue("order", "1,1,1");
        xml.Save(w.configPath);
        bool rejected = false;
        try { Preferences.Import(w.configPath); } catch (InvalidDataException) { rejected = true; }
        Expect(rejected, "reject malformed order");
        xml.Element("appearance").Remove();
        xml.Save(w.configPath);
        var legacy = Preferences.Import(w.configPath);
        Expect(legacy.Look.Mode == 0 && legacy.Look.Theme == 0 && legacy.Look.Opacity == 100 &&
            !legacy.Visible(Preferences.Language), "1.5 XML migration");
        Expect(Gesture(Forms.Keys.Control) == 5 && Gesture(Forms.Keys.Shift) == 6 && Gesture(Forms.Keys.None) == 4,
            "wheel modifiers");
        for (int i = 1; i <= 4; i++)
            using (var icon = DrawIcon(i, 100, "Игры", false)) Expect(icon.Width > 0, "dynamic icons");
        w.TrayAction(7, -1);
        w.timer.Stop();
        Expect(w.brightnessDelta == -10, "large step");
        w.brightnessDelta = 0;
        w.Get<Slider>("MiniSlider").Value = 41;
        w.timer.Stop();
        Expect(w.pending[Panel.Brightness] == 41 && w.light.Value == 41, "mini slider");
        w.pending.Clear();
        w.win.Close();
        File.Delete(w.configPath);
    }
}
