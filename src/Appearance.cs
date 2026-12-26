using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

sealed class Appearance
{
    public static readonly string[] Themes = { "Midnight", "Light", "OLED", "Deep Space", "Forest", "Mocha", "Системная", "Nord", "Graphite", "Lavender", "Sunset" };
    public static readonly string[] Modes = { "Обычный", "Компактный", "Минимальный", "Dock" };
    public static readonly string[] Anchors = { "Справа внизу", "Слева внизу", "Справа вверху", "Слева вверху",
        "У курсора", "У значка", "Запоминать" };
    public static readonly string[] Icons = { "Логотип", "Процент", "Солнце", "Профиль", "Луна ночью" };
    public static readonly string[] Actions = { "Виджет", "Меню", "Ночной режим", "Компактный вид", "Настройки",
        "Профили", "Яркость", "Крупный шаг", "Закрепить", "Минимальный вид", "Без действия" };
    public static readonly string[] Gestures = { "Левая кнопка", "Правая кнопка", "Средняя кнопка", "Двойной клик",
        "Колёсико", "Ctrl + колёсико", "Shift + колёсико" };
    public static readonly int[] DefaultOrder = { 64, 128, 1, 32, 2, 4, 8, 16 };
    public int[] Order = DefaultOrder.ToArray(), Bindings = { 0, 1, 2, 3, 6, 5, 7 };
    public int Theme, Mode, Anchor, Icon, HideDelay, Radius = 18, Opacity = 100;
    public int Left = int.MinValue, Top = int.MinValue;
    public bool SystemAccent, Glass, Shadow, Snap, Pinned, Animate = true;
    public string Accent = "", Sun = "";

    public Appearance Copy()
    {
        var result = (Appearance)MemberwiseClone();
        result.Order = Order.ToArray();
        result.Bindings = Bindings.ToArray();
        return result;
    }

    public static bool ValidHex(string text)
    {
        return text != null && (text == "" || Regex.IsMatch(text, @"^#[0-9A-Fa-f]{6}$"));
    }

    public XElement ToXml()
    {
        return new XElement("appearance", new XAttribute("theme", Theme), new XAttribute("accent", Accent),
            new XAttribute("systemAccent", SystemAccent), new XAttribute("sun", Sun), new XAttribute("opacity", Opacity),
            new XAttribute("radius", Radius), new XAttribute("glass", Glass), new XAttribute("shadow", Shadow),
            new XAttribute("animate", Animate), new XAttribute("mode", Mode), new XAttribute("order", string.Join(",", Order)),
            new XAttribute("anchor", Anchor), new XAttribute("left", Left), new XAttribute("top", Top),
            new XAttribute("snap", Snap), new XAttribute("pinned", Pinned), new XAttribute("hideDelay", HideDelay),
            new XAttribute("icon", Icon), new XAttribute("bindings", string.Join(",", Bindings)));
    }

    public static Appearance Read(XElement x)
    {
        if (x == null) return new Appearance();
        try
        {
            var a = new Appearance {
                Theme = (int)x.Attribute("theme"), Accent = (string)x.Attribute("accent"),
                Sun = (string)x.Attribute("sun"), SystemAccent = (bool)x.Attribute("systemAccent"),
                Opacity = (int)x.Attribute("opacity"), Radius = (int)x.Attribute("radius"),
                Glass = (bool)x.Attribute("glass"), Shadow = (bool)x.Attribute("shadow"),
                Animate = (bool)x.Attribute("animate"), Mode = (int)x.Attribute("mode"),
                Order = ((string)x.Attribute("order") ?? "").Split(',').Select(int.Parse).ToArray(),
                Anchor = (int)x.Attribute("anchor"), Left = (int)x.Attribute("left"), Top = (int)x.Attribute("top"),
                Snap = (bool)x.Attribute("snap"), Pinned = (bool)x.Attribute("pinned"),
                HideDelay = (int)x.Attribute("hideDelay"), Icon = (int)x.Attribute("icon"),
                Bindings = ((string)x.Attribute("bindings") ?? "").Split(',').Select(int.Parse).ToArray()
            };
            if (a.Theme >= 0 && a.Theme < Themes.Length && a.Mode >= 0 && a.Mode < Modes.Length &&
                a.Icon >= 0 && a.Icon < Icons.Length && a.Anchor >= 0 && a.Anchor < Anchors.Length &&
                a.Order.OrderBy(n => n).SequenceEqual(DefaultOrder.OrderBy(n => n)) && ValidHex(a.Accent) &&
                ValidHex(a.Sun) && a.Opacity >= 60 && a.Opacity <= 100 && a.Radius >= 0 && a.Radius <= 32 &&
                a.HideDelay >= 0 && a.HideDelay <= 10 && a.Bindings.Length == Gestures.Length &&
                a.Bindings.All(n => n >= 0 && n < Actions.Length) && a.Bindings.Take(4).Contains(1)) return a;
        }
        catch (Exception) { }
        return new Appearance();
    }
}
