using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Luma
{
    readonly DispatcherTimer hideTimer = new DispatcherTimer();
    int visibilityToken;

    void SetupMotion()
    {
        hideTimer.Tick += delegate
        {
            hideTimer.Stop();
            if (!win.IsActive && ShouldAutoHide()) HidePanel();
        };
        win.Activated += delegate { hideTimer.Stop(); };
        win.SourceInitialized += delegate { ApplyGlass(); };
        foreach (var window in new[] { win, settings })
        {
            window.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(AnimateSwitch));
            window.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(AnimateSwitch));
            window.PreviewMouseMove += Hover;
            window.MouseLeave += delegate { HoverButton(null); };
        }
    }

    static DoubleAnimation Tween(double from, double to)
    {
        return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(170)) {
            FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
    }

    void FadeIn(UIElement element)
    {
        if (CurrentLook.Animate) element.BeginAnimation(UIElement.OpacityProperty, Tween(0, 1));
    }

    void AnimateSwitch(object sender, RoutedEventArgs e)
    {
        var box = e.OriginalSource as CheckBox;
        if (box == null || filling || !box.IsVisible || !CurrentLook.Animate || box.Template == null) return;
        var knob = box.Template.FindName("Knob", box) as FrameworkElement;
        if (knob == null) return;
        var shift = new TranslateTransform();
        knob.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.XProperty, Tween(box.IsChecked == true ? -16 : 16, 0));
    }

    Button hovered;

    void Hover(object sender, MouseEventArgs e)
    {
        if (!CurrentLook.Animate) return;
        var element = e.OriginalSource as DependencyObject;
        while (element is Visual && !(element is Button)) element = VisualTreeHelper.GetParent(element);
        HoverButton(element as Button);
    }

    void HoverButton(Button button)
    {
        if (hovered == button) return;
        foreach (Button item in new[] { hovered, button })
        {
            if (item == null || item.Template == null || !item.IsEnabled || !CurrentLook.Animate) continue;
            var border = item.Template.FindName("B", item) as Border;
            if (border != null)
                border.BeginAnimation(UIElement.OpacityProperty, item == button ? Tween(1,.72) : Tween(.72,1));
        }
        hovered = button;
    }

    void AnimateSize(Size old)
    {
        if (!CurrentLook.Animate || editing || !win.IsVisible || old.Height < 40 || win.ActualHeight < 40) return;
        var scale = new ScaleTransform();
        var frame = Get<Border>("Surface");
        frame.RenderTransformOrigin = new Point(.5, preferences.Look.Anchor == 2 || preferences.Look.Anchor == 3 ? 0 : 1);
        frame.RenderTransform = scale;
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(Clamp(old.Height / win.ActualHeight, .82, 1.05), 1));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(Clamp(old.Width / win.Width, .85, 1.05), 1));
    }

    // Only the visual thumb travels. The monitor receives a single target value.
    void MoveToPreset(int target)
    {
        double before = light.Value;
        light.Value = target;
        if (!CurrentLook.Animate || !light.IsVisible || light.Template == null) return;
        var track = light.Template.FindName("PART_Track", light) as Track;
        if (track == null || track.Thumb == null) return;
        var shift = new TranslateTransform();
        track.Thumb.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.XProperty, Tween((before-target)*(track.ActualWidth-track.Thumb.ActualWidth)/100,0));
    }

    void DelayHide()
    {
        hideTimer.Stop();
        hiddenByFocus.Restart();
        if (preferences.Look.HideDelay == 0) { HidePanel(); return; }
        hideTimer.Interval = TimeSpan.FromSeconds(preferences.Look.HideDelay);
        hideTimer.Start();
    }

    void HidePanel()
    {
        hideTimer.Stop();
        int token = ++visibilityToken;
        if (!preferences.Look.Animate || trial != 0) { win.Hide(); return; }
        var fade = Tween(win.Opacity,0);
        fade.Completed += delegate { if (token == visibilityToken && !editing) win.Hide(); };
        win.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    void ShowPanel()
    {
        visibilityToken++;
        hideTimer.Stop();
        bool wasVisible = win.IsVisible;
        win.BeginAnimation(UIElement.OpacityProperty, null);
        anchored = false;
        if (preferences.Look.Anchor == 4 || preferences.Look.Anchor == 5) moved = false;
        win.Show();
        Position();
        if (!wasVisible)
        {
            FadeIn(win);
            if(CurrentLook.Animate)
            {
                var shift=new TranslateTransform();
                Get<Border>("Surface").RenderTransform=shift;
                shift.BeginAnimation(TranslateTransform.YProperty,Tween(6,0));
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AccentPolicy { public int State, Flags, Tint, Animation; }
    [StructLayout(LayoutKind.Sequential)]
    struct CompositionData { public int Attribute; public IntPtr Data; public int Size; }
    [DllImport("user32.dll")]
    static extern bool SetWindowCompositionAttribute(IntPtr handle, ref CompositionData data);

    void ApplyGlass()
    {
        var handle = new WindowInteropHelper(win).Handle;
        if (handle == IntPtr.Zero) return;
        IntPtr memory = IntPtr.Zero;
        try
        {
            bool allowed = preferences.Look.Glass && !SystemParameters.HighContrast &&
                (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "EnableTransparency", 1) != 0;
            // Windows ignores unsupported accent policies. Keep the WPF background as a fallback.
            var accent = new AccentPolicy { State = allowed ? 4 : 0, Tint = allowed ? 0x22141414 : 0 };
            int size = Marshal.SizeOf(accent);
            memory = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(accent, memory, false);
            var data = new CompositionData { Attribute = 19, Data = memory, Size = size };
            SetWindowCompositionAttribute(handle, ref data);
        }
        catch (Exception) { }
        finally { if (memory != IntPtr.Zero) Marshal.FreeHGlobal(memory); }
    }
}
