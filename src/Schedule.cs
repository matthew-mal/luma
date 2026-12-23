using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

// Daily wall-clock times are independent of the language and date format in Windows.
sealed class Schedule
{
    internal sealed class Point
    {
        public readonly int Minute, Level, Color;
        public Point(int minute, int level, int color = 0)
        {
            if (color != 0 && color != 4 && color != 5 && color != 8 && color != 11)
                throw new ArgumentException("Неизвестный режим цвета.");
            Minute = minute;
            Level = level;
            Color = color;
        }
        public string Time { get { return Format(Minute); } }
    }

    public const int Limit = 12;
    public readonly bool Enabled;
    public readonly int FadeMinutes;
    public readonly Point[] Points;

    public readonly Schedule[] Days;

    public Schedule(bool enabled, Schedule[] days) : this(enabled, days[0].FadeMinutes, days[0].Points)
    {
        if (days.Length != 7 || days.Any(d => d.Days != null)) throw new ArgumentException("Нужны семь дней.");
        Days = days.ToArray();
    }

    public static int Weekday(DateTime date) { return ((int)date.DayOfWeek + 6) % 7; }
    public Schedule Day(DateTime date) { return Days == null ? this : Days[Weekday(date)]; }

    public Schedule() : this(false, 15, new[] {
        new Point(0, 20), new Point(420, 50), new Point(720, 80),
        new Point(1080, 50), new Point(1260, 30) }) { }

    public Schedule(bool enabled, int fade, IEnumerable<Point> points)
    {
        Enabled = enabled;
        FadeMinutes = fade;
        Points = points.OrderBy(p => p.Minute).ToArray();
        if (Points.Length < 2 || Points.Length > Limit || fade < 0 || fade > 60 ||
            Points.Any(p => p.Minute < 0 || p.Minute >= 1440 || p.Level < 0 || p.Level > 100))
            throw new ArgumentException("Проверьте время и яркость в расписании.");
        if (Points.Select(p => p.Minute).Distinct().Count() != Points.Length)
            throw new ArgumentException("Время не должно повторяться.");
    }

    public static string Format(int minute)
    {
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", minute / 60, minute % 60);
    }

    public static int Parse(string text)
    {
        DateTime time;
        if (!DateTime.TryParseExact(text.Trim(), new[] { "H:mm", "HH:mm" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
            throw new ArgumentException("Введите время от 00:00 до 23:59.");
        return time.Hour * 60 + time.Minute;
    }

    public Point Current(DateTime now)
    {
        int minute = now.Hour * 60 + now.Minute;
        return Array.FindLast(Day(now).Points, p => p.Minute <= minute) ?? Day(now.AddDays(-1)).Points.Last();
    }

    public DateTime Start(DateTime now)
    {
        DateTime start = now.Date.AddMinutes(Current(now).Minute);
        return start > now ? start.AddDays(-1) : start;
    }

    public DateTime Next(DateTime now)
    {
        int minute = now.Hour * 60 + now.Minute;
        var point = Array.Find(Day(now).Points, p => p.Minute > minute);
        DateTime tomorrow = now.Date.AddDays(1);
        return point == null ? tomorrow.AddMinutes(Day(tomorrow).Points[0].Minute) : now.Date.AddMinutes(point.Minute);
    }

    public DateTime End(DateTime now)
    {
        DateTime start = Start(now);
        DateTime end = start.AddMinutes(Day(start).FadeMinutes);
        DateTime next = Next(now);
        return end < next ? end : next;
    }

    public int LevelAt(DateTime now)
    {
        DateTime start = Start(now);
        return Interpolate(Current(start.AddTicks(-1)).Level, Current(now).Level, start, End(now), now);
    }

    public static int Interpolate(int from, int to, DateTime start, DateTime end, DateTime now)
    {
        if (now >= end || start >= end) return to;
        if (now <= start) return from;
        double fraction = (now - start).TotalSeconds / (end - start).TotalSeconds;
        return (int)Math.Round(from + (to - from) * fraction, MidpointRounding.AwayFromZero);
    }

    public bool SameAs(Schedule other)
    {
        return XNode.DeepEquals(ToXml(), other.ToXml());
    }

    public XElement ToXml()
    {
        if (Days != null)
            return new XElement("schedule", new XAttribute("enabled", Enabled), Days.Select(d => d.ToXml()));
        return new XElement("schedule", new XAttribute("enabled", Enabled), new XAttribute("fade", FadeMinutes),
            Points.Select(p => new XElement("point", new XAttribute("time", p.Time), new XAttribute("level", p.Level),
                p.Color == 0 ? null : new XAttribute("color", p.Color))));
    }

    public static Schedule ParseXml(XElement element)
    {
        bool enabled = (bool)element.Attribute("enabled");
        var days = element.Elements("schedule").ToArray();
        if (days.Length != 0)
        {
            if (days.Length != 7 || days.Any(d => d.HasElements && d.Element("schedule") != null))
                throw new ArgumentException("Некорректная неделя.");
            return new Schedule(enabled, days.Select(ParseXml).ToArray());
        }
        return new Schedule(enabled, (int)element.Attribute("fade"),
            element.Elements("point").Select(p => new Point(Parse((string)p.Attribute("time") ?? ""),
                (int)p.Attribute("level"), (int?)p.Attribute("color") ?? 0)));
    }

    public static Schedule FromXml(XElement element)
    {
        if (element == null) return new Schedule();
        try { return ParseXml(element); }
        catch (Exception) { return new Schedule(); }
    }
}

// One transition starts from the actual monitor reading, including after a manual hold.
sealed class BrightnessFade
{
    readonly DateTime start, end;
    readonly int from;
    public readonly int Target;

    public BrightnessFade(Schedule schedule, DateTime now, int actual)
    {
        start = now;
        from = actual;
        Target = schedule.Current(now).Level;
        end = schedule.End(now);
        if (schedule.Day(schedule.Start(now)).FadeMinutes > 0 && end <= now)
        {
            // Login, resume or enabling between points: ease into the current level.
            end = now.AddSeconds(Math.Min(30, (schedule.Next(now) - now).TotalSeconds));
        }
    }

    public int Value(DateTime now) { return Schedule.Interpolate(from, Target, start, end, now); }
}
