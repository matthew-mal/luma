using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

partial class Luma
{
    bool showIndicator;
    Window indicator;
    TextBlock percentage;
    Border fill;
    readonly DispatcherTimer fadeOut = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };

    void CreateIndicator()
    {
        var row = new Grid();
        row.Children.Add(new TextBlock { Text = "\uE706", FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            FontSize = 21, VerticalAlignment = VerticalAlignment.Center, Foreground = Paint("#FFCB6D") });
        row.Children.Add(new Border { Background = Paint("#454C5D"), Height = 6, Width = 152,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(34,0,0,0), CornerRadius = new CornerRadius(3) });
        fill = new Border { Background = Paint("#FFCB6D"), Height = 6, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(34,0,0,0), CornerRadius = new CornerRadius(3) };
        row.Children.Add(fill);
        percentage = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Paint("#F6F7FC") };
        row.Children.Add(percentage);
        indicator = new Window {
            Width = 276, Height = 56, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Focusable = false,
            AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, IsHitTestVisible = false,
            Content = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(16,0,16,0),
                BorderBrush = Paint("#495162"), BorderThickness = new Thickness(1), Background = Paint("#F5191D26"), Child = row }
        };
        fadeOut.Tick += delegate
        {
            fadeOut.Stop();
            var animation = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
            animation.Completed += delegate { if (!fadeOut.IsEnabled && indicator != null) indicator.Hide(); };
            indicator.BeginAnimation(UIElement.OpacityProperty, animation);
        };
        indicator.Closed += delegate { fadeOut.Stop(); indicator = null; };
    }

    void ShowIndicator(int value, int position, bool preview = false)
    {
        if (!preview && !preferences.Indicator) return;
        if (indicator == null) CreateIndicator();
        var area = SystemParameters.WorkArea;
        indicator.Left = area.Left + (area.Width - indicator.Width) / 2;
        indicator.Top = position == 1 ? area.Top + 35 : position == 2 ?
            area.Top + (area.Height - indicator.Height) / 2 : area.Bottom - indicator.Height - 35;
        fill.Width = value * 1.52;
        percentage.Text = value + "%";
        fadeOut.Stop();
        double start = indicator.IsVisible ? indicator.Opacity : 0;
        indicator.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(start, 1, TimeSpan.FromMilliseconds(100)));
        indicator.Show();
        fadeOut.Start();
    }
}
