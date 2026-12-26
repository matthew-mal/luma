using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

partial class Luma
{
    // One brush per original color keeps code-created controls and XAML in sync.
    readonly Dictionary<string, SolidColorBrush> sources = new Dictionary<string, SolidColorBrush>();
    readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
    static readonly string[] originals = ("FFCB6D E1E5EF 50402C 2B303B FFD58B FFAF70 72DBB8 AFC4FF " +
        "142449 F6F7FC 464E60 A7BBFE 414856 252A34 191D26 404655 ADC0FF C3CEE1 BBD1FF 343A47 BBC6DA " +
        "BDD0FF AFB9CC B6BFCE 465269 FFB5A5 222833 B9C2D3 B7CBFF FFD18A BED1FF CFD9F0 39404F " +
        "364662 C8DAFF 454C5D 495162 F5191D26 FFFFFF").Split(' ');

    // Background, card, button, foreground, secondary, accent, brightness.
    static readonly string[] palettes = {
        "191D26 222833 2B303B F6F7FC BBC6DA AFC4FF FFCB6D",
        "F8F9FC E9EDF5 E0E6F1 182336 46546D 315ABD A05600",
        "000000 101010 202020 FFFFFF C2C2C2 C0D4FF FFD075",
        "14132A 211F3D 302B51 F4F0FF C5BDE6 BFA5FF FFAFC6",
        "0F211F 192F2A 244139 E8FFF3 B4D1C6 82E2B6 FFCE77",
        "251D1B 342825 483733 FFF6EA DCC1AE EBB58E FFCE83",
        "191D26 222833 2B303B F6F7FC BBC6DA AFC4FF FFCB6D", // system theme resolves to 0 or 1
        "252E3D 303C50 3A485D ECEFF4 C1CCDA 88C0D0 EBCB8B",
        "1D1D1F 28282A 333338 F5F5F7 C5C5C9 C5D7DF E5E5EA",
        "F2EEFF EBE3FF E0D7FC 291F44 4F4267 7548B4 8F4F75",
        "281C2B 382138 4A2D3C FFF2E7 E3C3CE FF967F FFCD78"
    };
    Color paletteAccent, paletteSun;
    int resolvedTheme = -1;
    Color resolvedAccent;
    DateTime nextThemeCheck;
    static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

    Brush Paint(string hex)
    {
        SolidColorBrush brush;
        return brushes.TryGetValue(hex, out brush) ? brush : new SolidColorBrush(ColorOf(hex));
    }

    static Color Blend(Color a, Color b, double amount)
    {
        return Color.FromRgb((byte)(a.R + (b.R-a.R)*amount), (byte)(a.G + (b.G-a.G)*amount),
            (byte)(a.B + (b.B-a.B)*amount));
    }

    static double Linear(byte n)
    {
        double value = n / 255.0;
        return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }

    static double Lum(Color c)
    {
        return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
    }

    static double Contrast(Color a, Color b)
    {
        double x = Lum(a) + .05, y = Lum(b) + .05;
        return Math.Max(x, y) / Math.Min(x, y);
    }

    static Color Ink(Color c) { return Lum(c) > .179 ? Colors.Black : Colors.White; }

    static Color Readable(Color color, Color background)
    {
        for (int i = 0; i < 10 && Contrast(background, color) < 4.5; i++)
            color = Blend(color, Ink(background), .2);
        return color;
    }

    static int SystemTheme()
    {
        try
        {
            return (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 0) == 1 ? 1 : 0;
        }
        catch (Exception) { return 0; }
    }

    void ApplyTheme(Appearance look)
    {
        resolvedTheme = look.Theme == 6 ? SystemTheme() : look.Theme;
        var colorset = palettes[resolvedTheme].Split(' ');
        Func<int,Color> get = n => ColorOf("#" + colorset[n]);
        Color bg = get(0), card = get(1), button = get(2), fg = get(3), muted = get(4);
        paletteAccent = get(5);
        paletteSun = get(6);
        resolvedAccent = SystemParameters.WindowGlassColor;
        Color accent = look.SystemAccent ? Color.FromRgb(resolvedAccent.R, resolvedAccent.G, resolvedAccent.B) :
            look.Accent == "" ? paletteAccent : ColorOf(look.Accent);
        Color sun = look.Sun == "" ? paletteSun : ColorOf(look.Sun);
        bool original = resolvedTheme == 0 && !look.SystemAccent && look.Sun == "" && look.Accent == "";
        Color selection = Blend(button, accent, .24);
        foreach (var key in originals)
        {
            Color c = ColorOf("#" + key);
            if (!original)
            {
                switch (key)
                {
                    case "191D26": case "F5191D26": c = bg; break;
                    case "222833": case "252A34": c = card; break;
                    case "2B303B": c = button; break;
                    case "F6F7FC": case "E1E5EF": case "FFFFFF": c = fg; break;
                    case "AFC4FF": case "A7BBFE": c = accent; break;
                    case "142449": c = Ink(accent); break;
                    case "FFCB6D": c = Readable(sun, bg); break;
                    case "50402C": c = Blend(button, sun, .25); break;
                    case "FFD58B": c = Readable(sun, Blend(button, sun, .25)); break;
                    case "343A47": case "39404F": c = Blend(bg, fg, .18); break;
                    case "464E60": case "414856": case "465269": case "404655":
                    case "454C5D": case "495162": c = Blend(bg, fg, .36); break;
                    case "FFAF70": case "72DBB8": case "FFB5A5": case "FFD18A": c = Readable(c, bg); break;
                    case "364662": c = selection; break;
                    case "C8DAFF": c = Readable(accent, selection); break;
                    case "BDD0FF": case "BBD1FF": case "B7CBFF": case "BED1FF": case "ADC0FF":
                        c = Readable(accent, button); break;
                    default: c = muted; break;
                }
            }
            SolidColorBrush b;
            if (!brushes.TryGetValue("#" + key, out b))
            {
                // WPF can freeze a plain brush when sealing a template. Bind the displayed
                // brush to a private color source so every live instance can be recolored.
                var source = new SolidColorBrush(c);
                sources.Add("#" + key, source);
                b = new SolidColorBrush();
                System.Windows.Data.BindingOperations.SetBinding(b, SolidColorBrush.ColorProperty,
                    new System.Windows.Data.Binding("Color") { Source = source });
                brushes.Add("#" + key, b);
                win.Resources["C" + key] = b;
            }
            else sources["#" + key].Color = c;
        }
        var root = Get<Border>("Surface");
        root.Background = new SolidColorBrush(bg) { Opacity = look.Opacity / 100.0 };
        root.CornerRadius = new CornerRadius(look.Radius);
        light.Foreground = Get<Slider>("MiniSlider").Foreground = new SolidColorBrush(sun);
        root.Effect = !look.Shadow ? null : new System.Windows.Media.Effects.DropShadowEffect {
            Color = Colors.Black, Opacity = .38, BlurRadius = 16, ShadowDepth = 3, Direction = 270 };
        root.Margin = new Thickness(look.Shadow ? 14 : 0);
    }

    void WatchSystemTheme()
    {
        if (DateTime.UtcNow < nextThemeCheck) return;
        nextThemeCheck = DateTime.UtcNow.AddSeconds(3);
        var look = CurrentLook;
        if ((look.Theme == 6 && SystemTheme() != resolvedTheme) ||
            (look.SystemAccent && SystemParameters.WindowGlassColor != resolvedAccent))
        {
            ApplyTheme(look);
            if (editing) RenderSwatches();
        }
    }
}
