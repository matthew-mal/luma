using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

sealed partial class Panel
{
    // MAG 245F X24 only. Never accept arbitrary VCP codes from XML or a profile.
    public static bool ValidControl(byte code, int value, int limit)
    {
        if (code == 0x60) return value == 15 || value == 17 || value == 18;
        if (code == 0xd6) return value == 5;
        if (code == 0x87) return limit == 5 && value >= 0 && value <= 5;
        return (code == 0x12 || code == 0x16 || code == 0x18 || code == 0x1a) &&
            limit == 100 && value >= 0 && value <= limit;
    }

    public int ControlValue(byte code)
    {
        uint kind, value, max;
        if (!found || !Target.Extended || !ValidControl(code, code == 0x60 ? 17 : code == 0xd6 ? 5 : 0, code == 0x87 ? 5 : 100) ||
            !GetVCPFeatureAndVCPFeatureReply(handle,code,out kind,out value,out max)) return -1;
        if (code == 0xd6) return value == 1 && max == 5 ? 1 : -1;
        return ValidControl(code,(int)value,(int)max) ? (int)value : -1;
    }

    public void SetControl(byte code, int value)
    {
        if (!ValidControl(code,value,code == 0x87 ? 5 : 100) || ControlValue(code) < 0 ||
            !SetVCPFeature(handle,code,(uint)value)) throw new InvalidOperationException("Монитор отклонил команду.");
        if (code == 0x60 || code == 0xd6) return;
        Thread.Sleep(180);
        if (ControlValue(code) != value) throw new InvalidOperationException("Значение не подтверждено. Для RGB выберите цвет «Свой».");
    }
}

partial class Luma
{
    static readonly byte[] deviceCodes = { 0x12, 0x16, 0x18, 0x1a, 0x87, 0x60, 0xd6 };
    static readonly string[] deviceNames = { "Контраст", "Красный", "Зелёный", "Синий", "Резкость", "Вход", "Питание" };

    void SetupHardware()
    {
        Get<Expander>("Advanced").Expanded += delegate { ScanHardware(); };
        On("ReadHardware", ScanHardware);
    }

    bool HardwareBusy()
    {
        if (!editing || !ExtendedControls || selectedMonitor == null || busy || installing || trial != 0 || pending.Count != 0)
        {
            Get<TextBlock>("DeviceFeedback").Text = "Дождитесь подключения MSI и завершения текущей операции.";
            return true;
        }
        return false;
    }

    async void ScanHardware()
    {
        var list = Get<StackPanel>("DeviceFields");
        list.Children.Clear();
        if (HardwareBusy()) return;
        busy = true;
        var note = Get<TextBlock>("DeviceFeedback");
        note.Text = "Чтение параметров…";
        try
        {
            var target = selectedMonitor;
            var values = await Task.Run(() =>
            {
                using (var m = new Panel(target)) return deviceCodes.Select(m.ControlValue).ToArray();
            });
            if (target != selectedMonitor || !editing) return;
            DrawHardware(list, values);
            note.Text = list.Children.Count == 0 ? "Монитор не сообщил поддерживаемые параметры." : "";
        }
        catch (Exception) { note.Text = "Ошибка DDC/CI при чтении монитора."; }
        finally { busy = false; }
    }

    void DrawHardware(StackPanel list, int[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] < 0) continue;
            byte code = deviceCodes[i];
            int value = values[i];
            if (code == 0x60)
            {
                var group = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
                foreach (int port in new[] { 17,18,15 })
                {
                    string label = port == 15 ? "DisplayPort" : "HDMI " + (port-16);
                    group.Children.Add(Tile(label, value == port, delegate
                    {
                        if (port != value) ApplyHardware(code,port,"Переключить вход на " + label +
                            "? Сигнал может пропасть. Для возврата может понадобиться кнопка на мониторе.");
                    }));
                }
                list.Children.Add(group);
            }
            else if (code == 0xd6)
                list.Children.Add(Tile("Выключить монитор…", false, () => ApplyHardware(code,5,
                    "Выключить выбранный монитор? Включить его снова может потребоваться физической кнопкой.")));
            else
            {
                var row = new DockPanel { Margin = new Thickness(0,3,0,3) };
                var slider = new Slider { Maximum = code == 0x87 ? 5 : 100, Value = value, IsSnapToTickEnabled = true };
                var label = new TextBlock { Text = value.ToString(), Width = 36, VerticalAlignment = VerticalAlignment.Center };
                slider.ValueChanged += delegate { label.Text = ((int)slider.Value).ToString(); };
                var apply = Tile("Применить",false,() => ApplyHardware(code,(int)slider.Value,null));
                apply.Width = 91;
                DockPanel.SetDock(apply, Dock.Right);
                DockPanel.SetDock(label, Dock.Right);
                row.Children.Add(apply);
                row.Children.Add(label);
                row.Children.Add(new TextBlock { Text = deviceNames[i], Width = 82, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(slider);
                list.Children.Add(row);
            }
        }
    }

    async void ApplyHardware(byte code, int value, string question)
    {
        if (HardwareBusy()) return;
        if (question != null && MessageBox.Show(settings,question,ScreenName,MessageBoxButton.YesNo,
            MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (HardwareBusy()) return;
        var target = selectedMonitor;
        var note = Get<TextBlock>("DeviceFeedback");
        busy = true;
        note.Text = "Применение…";
        try
        {
            await Task.Run(() => { using (var panel = new Panel(target)) panel.SetControl(code,value); });
            note.Text = question == null ? "Монитор подтвердил значение." : "Команда отправлена.";
            LogEvent("DDC/CI · " + deviceNames[Array.IndexOf(deviceCodes,code)]);
            if (question != null) Get<StackPanel>("DeviceFields").Children.Clear();
        }
        catch (Exception e) { note.Text = e.Message; LogEvent("Ошибка DDC/CI"); }
        finally { busy = false; }
    }
}
