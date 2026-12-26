using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Linq;
using Forms=System.Windows.Forms;

partial class Luma
{
    bool dockHover;
    void SetupDock()
    {
        On("UseDock",delegate {lookDraft.Mode=3;PreviewLook();});
        On("DockEdit",ToggleSettings);
        On("DockMoon",()=>ChangeTemporary(null,!nightOn));
        On("DockRate",()=>TogglePicker(Picker.Frequency));
        var surface=Get<StackPanel>("DockSurface");
        surface.PreviewMouseWheel+=AdjustBrightness;
        surface.MouseRightButtonUp+=delegate {if(!editing)ToggleSettings();};
        Get<TextBlock>("DockGrip").MouseLeftButtonDown+=DragPanel;
        var slider=Get<Slider>("DockLight");
        slider.ValueChanged+=delegate{if(!updating && slider.Value!=light.Value && !editing)light.Value=slider.Value;};
        win.MouseEnter+=delegate { dockHover=true; if(CurrentLook.Mode==3)RenderDock(true); };
        win.MouseLeave+=delegate { dockHover=false;if(CurrentLook.Mode==3 && !editing && trial==0 && !surface.IsMouseCaptureWithin)RenderDock(true); };
        foreach(string name in new[]{"ExpandDock","TinyDock","DockOpt0","DockOpt1","DockOpt2"})
            Get<CheckBox>(name).Click+=delegate {PreviewLook();};
        Get<Slider>("DockAlpha").ValueChanged+=delegate {if(!filling)PreviewLook();};
        On("NextTimer",()=>OpenPage("Clockwork"));
    }
    void RenderDock(bool dock)
    {
        ShowSection("DockSurface",dock);
        var root=Get<Border>("Surface");
        root.Opacity=1;
        if(!dock)return;
        var s=preferences.Smart;
        bool expanded=dockHover && (editing?Checked("ExpandDock"):s.Popup);
        bool small=!dockHover && (editing?Checked("TinyDock"):s.Small) && trial==0 && picker==Picker.Closed;
        root.Width=small?114:editing?364:420;
        root.Padding=new Thickness(10,9,10,9);
        win.Width=root.Width+2*root.Margin.Left;
        root.Opacity=dockHover?1.0:(editing?Value("DockAlpha"):s.DockAlpha)/100.0;
        ShowSection("DockLight",!small);
        string[] names={"DockRate","DockMoon","DockEdit"};
        for(int i=0;i<names.Length;i++)
            ShowSection(names[i],!small && (editing?Checked("DockOpt"+i):s.DockButtons.Contains((i+1).ToString())));
        ShowSection("DockExpanded",expanded);
        Get<TextBlock>("DockInfo").Text=ScreenName+"   ·   "+Reason();
        var grid=Get<UniformGrid>("DockScenes");
        grid.Children.Clear();
        for(int i=0;i<preferences.Profiles.Count;i++)
        {
            int index=i;
            var profile=preferences.Profiles[index];
            grid.Children.Add(ProfileTile(profile,false,()=>ApplyProfile(index)));
        }
        if(expanded) FadeIn(Get<StackPanel>("DockExpanded"));
        if(!editing)Position();
    }
    void OpenPage(string page)
    {
        if(!editing)ToggleSettings();
        if(editing){settings.Activate();OpenTab(page);}
    }
    void SetupSmartMenu(Forms.ContextMenuStrip menu)
    {
        var fav=new Forms.ToolStripMenuItem("Избранное");
        menu.Items.Add(fav);
        fav.DropDownOpening+=delegate
        {
            fav.DropDownItems.Clear();
            foreach(var name in preferences.Smart.Favorites.Split(',').Where(x=>pages.Contains(x)))
                fav.DropDownItems.Add(pageLabels[Array.IndexOf(pages,name)],null,delegate {OpenPage(name);});
            fav.DropDownItems.Add("Изменить…",null,delegate {OpenPage("Dock");});
        };
        menu.Items.Add("Таймеры",null,delegate{OpenPage("Clockwork");});
        menu.Items.Add("Центр управления",null,delegate{OpenPage("Center");});
        var pause=menu.Items.Add("Пауза автоматики",null,delegate { PauseAll(60); });
        menu.Opening+=delegate{pause.Text=Suspended?"Возобновить автоматику":"Пауза автоматики на час";};
    }
    void RenderFavorites()
    {
        var grid=Get<UniformGrid>("FavoriteFields");
        grid.Children.Clear();
        var selected=smartDraft.Favorites.Split(',').Where(name=>pages.Contains(name)).ToList();
        foreach(var name in pages)
        {
            grid.Children.Add(Tile(pageLabels[Array.IndexOf(pages,name)],selected.Contains(name),delegate
            {
                if(!selected.Remove(name))
                {
                    if(selected.Count==6){Notice("В избранном уже шесть разделов.");return;}
                    selected.Add(name);
                }
                smartDraft.Favorites=string.Join(",",selected);RenderFavorites();
            }));
        }
    }
}
