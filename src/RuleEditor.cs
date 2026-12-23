using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

partial class Luma
{
    readonly List<AppRule> ruleDrafts = new List<AppRule>();
    Profile nightDraft;

    void SetupRules()
    {
        On("RuleTab", () => OpenTab("Rule"));
        On("NightMode", () => ChangeTemporary(null, !nightOn));
        On("NewRule", delegate
        {
            if (drafts.Count == 0) { OpenTab("Profile"); Notice("Сначала создайте профиль."); return; }
            if (ruleDrafts.Count >= AppRule.Limit) return;
            ruleDrafts.Add(new AppRule { App = "", Target = drafts[0], Trigger = AppRule.Active });
            Get<CheckBox>("AutoProfiles").IsChecked = true;
            RenderRules();
            ((Border)Get<StackPanel>("RuleRows").Children[ruleDrafts.Count - 1]).BringIntoView();
        });
    }

    void LoadRules(Preferences options)
    {
        ruleDrafts.Clear();
        Get<CheckBox>("AutoProfiles").IsChecked = options.Automatic;
        Get<Slider>("RuleDelay").Value = options.Delay;
        Get<Slider>("NightLevel").Value = options.NightLevel;
        Get<CheckBox>("NotifyProfiles").IsChecked = options.NotifyProfiles;
        Get<CheckBox>("NotifyReturn").IsChecked = options.NotifyReturn;
        nightDraft = options.NightProfile == null ? null : drafts[options.Profiles.IndexOf(options.NightProfile)];
        foreach (var r in options.Rules)
            ruleDrafts.Add(new AppRule { App = r.App + ".exe", Trigger = r.Trigger,
                Target = drafts[options.Profiles.IndexOf(r.Target)] });
        RenderRules();
    }

    void RenderRules()
    {
        var list = Get<StackPanel>("RuleRows");
        list.Children.Clear();
        ruleDrafts.RemoveAll(r => !drafts.Contains(r.Target));
        if (!drafts.Contains(nightDraft)) nightDraft = null;
        Get<Button>("NewRule").IsEnabled = ruleDrafts.Count < AppRule.Limit;
        Get<TextBlock>("RuleHint").Text = drafts.Count == 0 ? "Сначала создайте профиль на вкладке «Профили»." :
            "Частота меняется только после ручного подтверждения режима на этом компьютере.";
        foreach (var rule in ruleDrafts)
        {
            var box = new StackPanel();
            var row = new DockPanel();
            var name = new TextBox { Text = rule.App, Background = Paint("#191D26"), Foreground = Paint("#F6F7FC"),
                VerticalContentAlignment = VerticalAlignment.Center, BorderBrush = Paint("#465269"),
                Padding = new Thickness(6,0,6,0), CaretBrush = Paint("#FFFFFF"), MaxLength = 124, ToolTip = "Имя файла, например cs2.exe" };
            name.TextChanged += delegate { rule.App = name.Text; };
            var remove = Tile("×", false, delegate { ruleDrafts.Remove(rule); RenderRules(); });
            remove.ToolTip = "Удалить правило";
            remove.Width = 26;
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            var pick = Tile("Файл…", false, delegate
            {
                var dialog = new OpenFileDialog { Filter = "Приложения Windows|*.exe", Title = "Выберите приложение" };
                if (dialog.ShowDialog(settings) == true) name.Text = dialog.SafeFileName;
            });
            pick.Width = 58;
            DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(pick);
            row.Children.Add(name);
            box.Children.Add(row);
            var triggers = new UniformGrid { Rows = 1, Margin = new Thickness(-3,4,-3,0) };
            for (int i = 0; i < AppRule.Labels.Length; i++)
            {
                int index = i;
                triggers.Children.Add(Tile(AppRule.Labels[i], i == rule.Trigger, delegate
                {
                    rule.Trigger = index;
                    RenderRules();
                }));
            }
            box.Children.Add(triggers);
            var profiles = new UniformGrid { Columns = 2, Margin = new Thickness(-3,2,-3,0) };
            foreach (var p in drafts)
                profiles.Children.Add(Tile(p.Name, p == rule.Target, delegate { rule.Target = p; RenderRules(); }));
            box.Children.Add(profiles);
            list.Children.Add(new Border { Background = Paint("#222833"), CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0,9,0,0), Padding = new Thickness(9), Child = box });
        }

        var choices = Get<UniformGrid>("NightChoices");
        choices.Children.Clear();
        choices.Children.Add(Tile("Тёплый свет", nightDraft == null, delegate { nightDraft = null; RenderRules(); }));
        foreach (var p in drafts)
            choices.Children.Add(Tile(p.Name, nightDraft == p, delegate { nightDraft = p; RenderRules(); }));
        ShowSection("NightControls", nightDraft == null);
    }

    bool ReadRules(Preferences options)
    {
        options.Automatic = Get<CheckBox>("AutoProfiles").IsChecked == true;
        options.Delay = (int)Get<Slider>("RuleDelay").Value;
        options.NightLevel = (int)Get<Slider>("NightLevel").Value;
        options.NotifyProfiles = Get<CheckBox>("NotifyProfiles").IsChecked == true;
        options.NotifyReturn = Get<CheckBox>("NotifyReturn").IsChecked == true;
        if (nightDraft != null && drafts.Contains(nightDraft))
            options.NightProfile = options.Profiles[drafts.IndexOf(nightDraft)];
        try
        {
            foreach (var r in ruleDrafts.Where(x => drafts.Contains(x.Target)))
            {
                string app = AppRule.Normalize(r.App);
                if (options.Rules.Any(x => x.Trigger == r.Trigger && x.App.Equals(app, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("Повтор правила для " + app + ".exe.");
                options.Rules.Add(new AppRule { App = app, Trigger = r.Trigger, Target = options.Profiles[drafts.IndexOf(r.Target)] });
            }
        }
        catch (ArgumentException ex)
        {
            OpenTab("Rule");
            Notice(ex.Message);
            Get<ScrollViewer>("PreferencesPage").ScrollToBottom();
            return false;
        }
        return true;
    }
}
