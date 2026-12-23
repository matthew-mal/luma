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
        public readonly int Minute, Level;
        public Point(int minute, int level) { Minute = minute; Level = level; }
        public string Time { get { return Format(Minute); } }
    }

    public const int Limit = 12;
    public readonly bool Enabled;
    public readonly int FadeMinutes;
    public readonly Point[] Points;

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

    public int Index(DateTime now)
    {
        int i = Array.FindLastIndex(Points, p => p.Minute <= now.Hour * 60 + now.Minute);
        return i < 0 ? Points.Length - 1 : i;
    }

    public DateTime Start(DateTime now)
    {
        DateTime start = now.Date.AddMinutes(Points[Index(now)].Minute);
        return start > now ? start.AddDays(-1) : start;
    }

    public DateTime Next(DateTime now)
    {
        DateTime next = now.Date.AddMinutes(Points[(Index(now) + 1) % Points.Length].Minute);
        return next <= now ? next.AddDays(1) : next;
    }

    // A close pair of points shortens the fade so the next transition never overlaps it.
    public DateTime End(DateTime now)
    {
        DateTime end = Start(now).AddMinutes(FadeMinutes);
        DateTime next = Next(now);
        return end < next ? end : next;
    }

    public int LevelAt(DateTime now)
    {
        int i = Index(now);
        int previous = Points[(i + Points.Length - 1) % Points.Length].Level;
        return Interpolate(previous, Points[i].Level, Start(now), End(now), now);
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
        return Enabled == other.Enabled && FadeMinutes == other.FadeMinutes &&
            Points.Length == other.Points.Length && Points.Zip(other.Points,
                (a, b) => a.Minute == b.Minute && a.Level == b.Level).All(equal => equal);
    }

    public XElement ToXml()
    {
        return new XElement("schedule", new XAttribute("enabled", Enabled), new XAttribute("fade", FadeMinutes),
            Points.Select(p => new XElement("point", new XAttribute("time", p.Time), new XAttribute("level", p.Level))));
    }

    public static Schedule FromXml(XElement element)
    {
        if (element == null) return new Schedule();
        try
        {
            return new Schedule((bool)element.Attribute("enabled"), (int)element.Attribute("fade"),
                element.Elements("point").Select(p => new Point(Parse((string)p.Attribute("time") ?? ""), (int)p.Attribute("level"))));
        }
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
        Target = schedule.Points[schedule.Index(now)].Level;
        end = schedule.End(now);
        if (schedule.FadeMinutes > 0 && end <= now)
        {
            // Login, resume or enabling between points: ease into the current level.
            end = now.AddSeconds(Math.Min(30, (schedule.Next(now) - now).TotalSeconds));
        }
    }

    public int Value(DateTime now) { return Schedule.Interpolate(from, Target, start, end, now); }
}
