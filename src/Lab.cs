using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Luma
{
    List<ImagePreset> imageDrafts=new List<ImagePreset>();
    int[] originalImage;
    readonly Slider[] imageSliders=new Slider[5];
    readonly DispatcherTimer labTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(320) };
    bool fillingLab,labWriting;
    int labSession;
    void SetupLab()
    {
        On("ReadImage",ReadImage);
        On("Pattern",Pattern);
        On("ImageBefore",()=>WriteImage(originalImage));
        On("ImageAfter",()=>WriteImage(ImageValues()));
        On("ImageUndo",delegate { if (originalImage!=null) {FillImage(originalImage);WriteImage(originalImage);} });
        On("ImageSave",delegate
        {
            string name=Field("ImageTitle");
            if (originalImage==null || name=="") { Notice("Сначала считайте параметры и задайте имя.");return; }
            imageDrafts.RemoveAll(p=>p.Name==name);
            if (imageDrafts.Count>=12) { Notice("Можно сохранить 12 пресетов изображения.");return; }
            imageDrafts.Add(new ImagePreset {Name=name,Values=ImageValues()});ShowImages();
        });
        labTimer.Tick+=delegate { if (labWriting) return;labTimer.Stop();if (Checked("ImageLive") && editing && activeTab=="Lab") WriteImage(ImageValues()); };
        for(int i=0;i<5;i++)
        {
            var row=new DockPanel {Margin=new Thickness(2,5,2,5)};
            var label=new TextBlock {Width=38,TextAlignment=TextAlignment.Right};
            DockPanel.SetDock(label,Dock.Right);
            row.Children.Add(label);
            row.Children.Add(new TextBlock { Text=deviceNames[i],Width=86 });
            var slider=imageSliders[i]=new Slider {Maximum=i==4?5:100,TickFrequency=1,IsSnapToTickEnabled=true};
            slider.ValueChanged+=delegate
            {
                label.Text=((int)slider.Value).ToString();
                if (fillingLab || originalImage==null || !Checked("ImageLive")) return;
                labTimer.Stop();labTimer.Start();
            };
            label.Text="0";
            row.Children.Add(slider);
            Get<StackPanel>("ImageFields").Children.Add(row);
        }
        EndLab();
    }
    void EndLab()
    {
        labSession++;labTimer.Stop();originalImage=null;
        Get<CheckBox>("ImageLive").IsChecked=false;
        Get<StackPanel>("ImageFields").IsEnabled=false;
        Get<TextBlock>("ImageNote").Text="Сначала снимите исходные параметры на MSI.";
    }
    void ShowImages()
    {
        var list=Get<StackPanel>("ImageList");
        list.Children.Clear();
        foreach (var item in imageDrafts)
        {
            var row=new DockPanel();
            var remove=Tile("×",false,delegate {imageDrafts.Remove(item);ShowImages();});
            DockPanel.SetDock(remove,Dock.Right);remove.Width=42;row.Children.Add(remove);
            row.Children.Add(Tile(item.Name,false,delegate
            {
                if (originalImage==null) {Notice("Сначала снимите исходные параметры.");return;}
                FillImage(item.Values);
                if (Checked("ImageLive")) WriteImage(item.Values);
            }));
            list.Children.Add(row);
        }
    }
    int[] ImageValues() { return imageSliders.Select(s=>(int)s.Value).ToArray(); }
    void FillImage(int[] v)
    {
        fillingLab=true;
        for(int i=0;i<v.Length;i++) imageSliders[i].Value=v[i];
        fillingLab=false;
    }
    async void ReadImage()
    {
        if (HardwareBusy()) { Notice("Дождитесь подключения MSI и завершения текущей операции.");return; }
        var target=selectedMonitor; int session=labSession;
        busy=true;
        try
        {
            int[] values=await Task.Run(()=>{using(var panel=new Panel(target)) return deviceCodes.Take(5).Select(panel.ControlValue).ToArray();});
            if(session!=labSession) return;
            if(values.Any(n=>n<0)) throw new InvalidOperationException();
            originalImage=values;FillImage(values);
            Get<StackPanel>("ImageFields").IsEnabled=true;
            Get<TextBlock>("ImageNote").Text="Сохранено в этом окне · "+string.Join(" / ",values);
        }
        catch(Exception) { Notice("Не удалось прочитать все пять значений."); }
        finally {busy=false;}
    }
    async void WriteImage(int[] values)
    {
        if(!editing || activeTab!="Lab" || originalImage==null || HardwareBusy()) {Notice("Проверьте исходные значения и подключение.");return;}
        labTimer.Stop();
        var target=selectedMonitor;
        int session=labSession;
        busy=labWriting=true;
        try
        {
            await Task.Run(()=> {
                using(var panel=new Panel(target))
                {
                    var before=deviceCodes.Take(5).Select(panel.ControlValue).ToArray();
                    if (before.Any(n=>n<0)) throw new InvalidOperationException("Не удалось проверить монитор.");
                    int k=0;
                    try
                    {
                        for(;k<5;k++) if(before[k]!=values[k]) panel.SetControl(deviceCodes[k],values[k]);
                    }
                    catch
                    {
                        for(int j=k;j>=0;j--) if (values[j]!=before[j])
                            try {panel.SetControl(deviceCodes[j],before[j]);} catch (Exception) {}
                        throw;
                    }
                }
            });
            if (labSession==session) Get<TextBlock>("ImageNote").Text="Монитор подтвердил · "+string.Join(" / ",values);
        }
        catch(Exception e) {labTimer.Stop();Get<CheckBox>("ImageLive").IsChecked=false;Notice("Проверьте значения. "+e.Message);}
        finally {busy=labWriting=false;}
    }
    void Pattern()
    {
        var area=SelectedArea();
        var canvas=new Grid { Background=Brushes.Black };
        var w=new Window {Owner=settings,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            Left=area.Left,Top=area.Top,Width=area.Width,Height=area.Height,Content=canvas};
        int page=0;
        Action draw=delegate
        {
            canvas.Children.Clear();
            int rows=page==0?4:page==1?1:24,cols=page==0?32:page==1?8:40;
            var grid=new System.Windows.Controls.Primitives.UniformGrid { Rows=rows,Columns=cols,Margin=new Thickness(0,0,0,44) };
            for(int i=0;i<rows*cols;i++)
            {
                int row=i/cols;
                byte n=(byte)(page==0?(i%cols)*255/31:page==1?255:(i+row)%2*255);
                int mask=page==1?i:page==2 || row==0?7:1<<(row-1);
                grid.Children.Add(new Border { Background=new SolidColorBrush(Color.FromRgb((byte)((mask&1)>0?n:0),
                    (byte)((mask&2)>0?n:0),(byte)((mask&4)>0?n:0))) });
            }
            canvas.Children.Add(grid);
            canvas.Children.Add(new TextBlock {Foreground=Brushes.White,Text="Luma    "+(page+1)+" / 3      Пробел или щелчок — дальше      Esc — закрыть",
                VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(12)});
        };
        Action next=delegate {page=(page+1)%3;draw();};
        w.KeyDown+=(s,e)=>{if(e.Key==Key.Escape) w.Close(); else if(e.Key==Key.Space) next();};
        w.MouseLeftButtonUp+=delegate {next();};w.MouseRightButtonUp+=delegate {w.Close();};
        draw();w.ShowDialog();
    }
}
