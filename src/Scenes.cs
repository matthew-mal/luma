using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Controls;

partial class Luma
{
    readonly Dictionary<string,Transition> scenePeers = new Dictionary<string,Transition>();
    Scene LiveScene { get { return activeOverride==null ? null : activeOverride.Scene; } }

    Transition SwitchHardware(Profile next)
    {
        return SwitchScreen(next,selectedMonitor,temporary,activeOverride,ModeFile);
    }

    // A session owns one baseline per display until restored, even across scene changes.
    async Task SwitchPeers(Profile next,Transition primary)
    {
        bool all=next!=null && next.Scene!=null && next.Scene.All;
        if (!all && scenePeers.Count==0) return;
        try
        {
            var screens=await Task.Run(()=>Panel.Devices());
            foreach (var device in screens.Where(d=>!d.Mirrored && d.Id!=monitors.Id && screens.Count(x=>x.Id==d.Id)==1))
            {
                Transition prior;
                if (!scenePeers.TryGetValue(device.Id,out prior) && !all) continue;
                try
                {
                    var path=Path.Combine(Path.GetDirectoryName(configPath),"confirmed-"+MonitorTarget.Key(device.Id)+".txt");
                    var change=await Task.Run(()=>SwitchScreen(all?next:null,device,
                        prior==null?null:prior.Baseline,prior==null?null:prior.Applied,path));
                    if (all) scenePeers[device.Id]=change;
                    else scenePeers.Remove(device.Id);
                    if (change.Warning!=null) primary.Warning=device.Model+" · "+change.Warning;
                }
                catch (Exception) { primary.Warning="Проверьте параметры экрана "+device.Model; }
            }
            if (!all && scenePeers.Count!=0)
            {
                primary.Warning="Не все дисплеи удалось восстановить. Проверьте подключение.";
                scenePeers.Clear();
            }
        }
        catch (Exception) { primary.Warning="Ошибка получения списка экранов."; }
    }

    void SetupScenes()
    {
        foreach (var id in new[]{"IsScene","SceneAll","SceneMute","SceneRest","IncludeContrast","IncludeShade"})
            Get<CheckBox>(id).Click+=delegate { ReadScene(); };
        foreach (var id in new[]{"SceneContrast","SceneShade"})
            Get<Slider>(id).ValueChanged+=delegate { ReadScene(); };
    }
    void ShowScene(Scene s)
    {
        Get<CheckBox>("IsScene").IsChecked=s!=null;
        ShowSection("SceneFields",s!=null);
        s=s??new Scene { Rest=preferences.Tools.Breaks };
        Get<CheckBox>("SceneAll").IsChecked=s.All;
        Get<CheckBox>("SceneRest").IsChecked=s.Rest;
        Get<CheckBox>("SceneMute").IsChecked=s.Silent;
        Get<CheckBox>("IncludeContrast").IsChecked=s.Contrast>=0;
        Get<CheckBox>("IncludeShade").IsChecked=s.Shade>=0;
        Get<Slider>("SceneContrast").Value=s.Contrast>=0?s.Contrast:70;
        Get<Slider>("SceneShade").Value=Math.Max(0,s.Shade);
    }
    void ReadScene()
    {
        if (readingProfile || draft==null) return;
        ShowSection("SceneFields",Checked("IsScene"));
        draft.Scene=!Checked("IsScene")?null:new Scene {
            All=Checked("SceneAll"),Silent=Checked("SceneMute"),Rest=Checked("SceneRest"),
            Contrast=Checked("IncludeContrast")?Value("SceneContrast"):-1,
            Shade=Checked("IncludeShade")?Value("SceneShade"):-1 };
    }
}
