using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Luma
{
    void SetupNext()
    {
        On("CommandPrompt",OpenCommands);
        On("DialLess",()=>ChangeBy(-preferences.Step));
        On("DialMore",()=>ChangeBy(preferences.Step));
        SetupScenes();
        SetupConditions();
        SetupLab();
        SetupPhone();
        On("ResumeNormal",ResumeNormal);
        On("SaveCsv",ExportStats);
        On("LearnClear",ClearLearning);
        Get<CheckBox>("UseDial").Click+=delegate { RenderDial(); };
        var dial=Get<Grid>("Dial");
        dial.PreviewMouseWheel+=AdjustBrightness;
        dial.MouseLeftButtonDown+=(s,e)=>{if (!editing && light.IsEnabled && Math.Abs(e.GetPosition(dial).X-dial.ActualWidth/2)<82) {dial.CaptureMouse();Turn(e.GetPosition(dial));e.Handled=true;}};
        dial.MouseMove+=(s,e)=>{if (dial.IsMouseCaptured) Turn(e.GetPosition(dial));};
        dial.MouseLeftButtonUp+=delegate {dial.ReleaseMouseCapture();};
        Get<Path>("DialTrack").Data=Arc(100);
        Get<CheckBox>("AdaptOn").Click+=delegate { if (Checked("AdaptOn")) Get<CheckBox>("Learn").IsChecked=true; };
        Get<CheckBox>("Learn").Click+=delegate { if (!Checked("Learn")) Get<CheckBox>("AdaptOn").IsChecked=false; };
    }

    static Geometry Arc(int percent)
    {
        double a=(-225+2.7*percent)*Math.PI/180;
        var end=new Point(83+68*Math.Cos(a),78+68*Math.Sin(a));
        var figure=new PathFigure { StartPoint=new Point(83-68/Math.Sqrt(2),78+68/Math.Sqrt(2)) };
        figure.Segments.Add(new ArcSegment(end,new Size(68,68),0,percent>66,SweepDirection.Clockwise,true));
        return new PathGeometry(new[] {figure});
    }
    void Turn(Point pos)
    {
        double dx=pos.X-Get<Grid>("Dial").ActualWidth/2,dy=pos.Y-80;
        if (dx*dx+dy*dy<400) return;
        double angle=Math.Atan2(dy,dx)*180/Math.PI;
        if (angle>90) angle-=360;
        if (angle < -225 || angle>45) return;
        light.Value=Math.Round((angle+225)/2.7);
    }
    void DrawDial(int n)
    {
        var path=Get<Path>("DialFill");
        path.Data=n==0?null:Arc(n);
    }
    void RenderDial()
    {
        bool on=(editing ? Checked("UseDial") : preferences.Next.Dial) && CurrentLook.Mode==0;
        ShowSection("Light",!on);
        ShowSection("BrightnessRow",!on);
        ShowSection("Dial",on);
        if (on) DrawDial((int)light.Value);
    }

    void LoadNext(Preferences p)
    {
        var f=Features.Read(p.Next.Xml(),drafts);
        conditions=f.Conditions;
        imageDrafts=f.Images;
        Get<CheckBox>("UseDial").IsChecked=f.Dial;
        Get<CheckBox>("Learn").IsChecked=f.Learn;
        Get<CheckBox>("AdaptOn").IsChecked=f.Adapt;
        Get<CheckBox>("UseCommands").IsChecked=f.Palette;
        foreach (var id in new[]{"NeedFull","NeedBattery","NeedMulti","NeedDusk","NeedUnlock"})
            Get<CheckBox>(id).IsChecked=false;
        Get<TextBox>("ConditionApp").Text="";
        Get<TextBox>("NeedFrom").Text=Get<TextBox>("NeedTo").Text="00:00";
        RenderConditions();
        RenderDial();
        ShowImages();
    }

    bool ReadNext(Preferences o)
    {
        o.Next.Dial=Checked("UseDial");
        o.Next.Learn=Checked("Learn");
        o.Next.Adapt=o.Next.Learn && Checked("AdaptOn");
        o.Next.Palette=Checked("UseCommands");
        o.Next.Images.AddRange(imageDrafts);
        foreach (var c in conditions.Where(c=>drafts.Contains(c.Rule.Target)))
        {
            if (c.Dusk && o.Plan.Location==null)
            { OpenTab("Schedule");Notice("Для правила заката нужен город.");return false; }
            var item=Condition.Read(c.Xml(),drafts);
            item.Rule.Target=o.Profiles[drafts.IndexOf(c.Rule.Target)];
            o.Next.Conditions.Add(item);
        }
        return true;
    }
}
