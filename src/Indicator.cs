using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Luma
{
    int overlayX, overlayY, overlayStyle;
    Grid numeric;
    TextBlock numberLabel;
    Ellipse ring, track;

    void LoadOverlay(Comfort o)
    {
        overlayX = o.X;
        overlayY = o.Y;
        SelectStyle(o.Style);
        Get<Slider>("Scale").Value = o.Scale;
        Get<Slider>("Density").Value = o.Opacity;
        Get<Slider>("Duration").Value = o.Duration;
        Get<CheckBox>("ShowDetails").IsChecked = o.Details;
    }

    void SelectStyle(int style)
    {
        overlayStyle = style;
        Choices("Styles", new[] { "Классика", "Мини", "Круг" }, style, SelectStyle);
    }

    void ReadOverlay(Comfort o)
    {
        o.X = overlayX;
        o.Y = overlayY;
        o.Style = overlayStyle;
        o.Scale = (int)Get<Slider>("Scale").Value;
        o.Opacity = (int)Get<Slider>("Density").Value;
        o.Duration = (int)Get<Slider>("Duration").Value;
        o.Details = Get<CheckBox>("ShowDetails").IsChecked == true;
    }

    bool Quiet { get { return LiveScene != null && LiveScene.Silent || preferences.Extra.Quiet && AppObservation.IsFull(); } }

    string ModeDetails(Profile item)
    {
        if (!preferences.Extra.Details || item == null) return "";
        return (item.Hz == 0 ? "" : " · " + item.Hz + " Гц") +
            (!colors.ContainsKey(item.Color) ? "" : " · " + colors[item.Color].Content);
    }

    void NotifyDetail(string name, string value)
    {
        LogEvent(name + " · " + value);
        if (preferences.Indicator && preferences.Extra.Details) NotifyMode(name, value);
    }

    bool showIndicator;
    Window indicator;
    Grid indicatorBar;
    StackPanel message;
    TextBlock heading, detail;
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
        indicatorBar = row;
        var body = new Grid();
        body.Children.Add(row);
        numeric = new Grid();
        track = new Ellipse { Width = 80, Height = 80, StrokeThickness = 5, Stroke = Paint("#454C5D") };
        ring = new Ellipse { Width = 80, Height = 80, StrokeThickness = 5, Stroke = Paint("#FFCB6D"),
            RenderTransformOrigin = new Point(.5,.5), RenderTransform = new RotateTransform(-90) };
        numberLabel = new TextBlock { Foreground = Paint("#F6F7FC"), FontSize = 19, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        numeric.Children.Add(track);
        numeric.Children.Add(ring);
        numeric.Children.Add(numberLabel);
        body.Children.Add(numeric);
        message = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        heading = new TextBlock { Foreground = Paint("#F6F7FC"), FontSize = 15, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis };
        detail = new TextBlock { Foreground = Paint("#B7CBFF"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        message.Children.Add(heading);
        message.Children.Add(detail);
        body.Children.Add(message);
        indicator = new Window {
            Width = 276, Height = 56, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Focusable = false,
            AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, IsHitTestVisible = false,
            Content = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(16,0,16,0),
                BorderBrush = Paint("#495162"), BorderThickness = new Thickness(1), Background = Paint("#F5191D26"), Child = body }
        };
        indicator.MouseLeftButtonDown += delegate
        {
            if (!editing || !indicator.IsHitTestVisible) return;
            fadeOut.Stop();
            try { indicator.DragMove(); }
            catch (InvalidOperationException) { }
            var area = SelectedArea();
            overlayX = Relative(indicator.Left - area.Left, area.Width - indicator.Width);
            overlayY = Relative(indicator.Top - area.Top, area.Height - indicator.Height);
            Notice("Положение индикатора выбрано. Нажмите «Сохранить».");
            fadeOut.Start();
        };
        fadeOut.Tick += delegate
        {
            fadeOut.Stop();
            if (!CurrentLook.Animate) { indicator.Hide(); return; }
            var animation = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
            animation.Completed += delegate { if (!fadeOut.IsEnabled && indicator != null) indicator.Hide(); };
            indicator.BeginAnimation(UIElement.OpacityProperty, animation);
        };
        indicator.Closed += delegate { fadeOut.Stop(); indicator = null; };
    }

    static int Relative(double value, double span)
    {
        return (int)Math.Round(Math.Min(1, Math.Max(0, value / Math.Max(1, span))) * 10000);
    }

    void ShowIndicator(int value, int position, bool preview = false)
    {
        if (!preview && (!preferences.Indicator || Quiet)) return;
        var o = preferences.Extra;
        if (preview) { o = new Comfort(); ReadOverlay(o); }
        if (indicator == null) CreateIndicator();
        message.Visibility = Visibility.Collapsed;
        indicatorBar.Visibility = o.Style == 0 ? Visibility.Visible : Visibility.Collapsed;
        numeric.Visibility = o.Style == 0 ? Visibility.Collapsed : Visibility.Visible;
        track.Visibility = ring.Visibility = o.Style == 2 ? Visibility.Visible : Visibility.Collapsed;
        ring.StrokeDashArray = new DoubleCollection { Math.Max(0,value) * Math.PI * .15, 50 };
        fill.Width = value * 1.52;
        percentage.Text = numberLabel.Text = value + "%";
        ShowOverlay(position, o, preview, o.Style);
    }

    void NotifyMode(string title, string reason)
    {
        if (Quiet) return;
        if (indicator == null) CreateIndicator();
        message.Visibility = Visibility.Visible;
        numeric.Visibility = indicatorBar.Visibility = Visibility.Collapsed;
        heading.Text = title;
        detail.Text = reason;
        ShowOverlay(preferences.Position, preferences.Extra, false, 0);
    }

    void ShowOverlay(int position, Comfort o, bool preview, int style)
    {
        var card = (Border)indicator.Content;
        card.LayoutTransform = new ScaleTransform(o.Scale / 100.0, o.Scale / 100.0);
        card.CornerRadius = new CornerRadius(style == 2 ? 52 : 16);
        card.Padding = new Thickness(style == 0 ? 16 : 0,0,style == 0 ? 16 : 0,0);
        indicator.Width = (style == 0 ? 276 : 100) * o.Scale / 100.0;
        indicator.Height = (style == 0 ? 56 : style == 1 ? 44 : 100) * o.Scale / 100.0;
        indicator.IsHitTestVisible = preview;
        var area = SelectedArea();
        double width = area.Width - indicator.Width, height = area.Height - indicator.Height;
        indicator.Left = area.Left + width * (o.X < 0 ? .5 : o.X / 10000.0);
        indicator.Top = area.Top + (o.Y >= 0 ? height * o.Y / 10000.0 :
            position == 1 ? 35 : position == 2 ? height / 2 : height - 35);
        fadeOut.Stop();
        fadeOut.Interval = TimeSpan.FromMilliseconds(Math.Max(preview ? 4000 : 0, o.Duration * 100));
        double start = indicator.IsVisible ? indicator.Opacity : 0;
        indicator.BeginAnimation(UIElement.OpacityProperty, null);
        indicator.Opacity = o.Opacity / 100.0;
        if (CurrentLook.Animate) indicator.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(start, indicator.Opacity, TimeSpan.FromMilliseconds(150)));
        indicator.Show();
        fadeOut.Start();
    }
}
