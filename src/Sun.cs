using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

// NOAA General Solar Position Calculations, https://gml.noaa.gov/grad/solcalc/solareqns.PDF
sealed class Sun
{
    internal static readonly Dictionary<string, Sun> Cities = new Dictionary<string, Sun> {
        {"Москва",new Sun(55.75,37.62)}, {"Санкт-Петербург",new Sun(59.94,30.31)},
        {"Екатеринбург",new Sun(56.84,60.61)}, {"Новосибирск",new Sun(55.03,82.92)},
        {"Казань",new Sun(55.79,49.12)}, {"Краснодар",new Sun(45.04,38.98)},
        {"Ростов-на-Дону",new Sun(47.23,39.72)}, {"Нижний Новгород",new Sun(56.33,44.0)},
        {"Самара",new Sun(53.2,50.15)}, {"Уфа",new Sun(54.74,55.97)},
        {"Пермь",new Sun(58.01,56.23)}, {"Владивосток",new Sun(43.12,131.89)},
        {"Минск",new Sun(53.90,27.56)}, {"Алматы",new Sun(43.24,76.95)},
        {"Астана",new Sun(51.17,71.43)}, {"Тбилиси",new Sun(41.72,44.79)},
        {"Киев",new Sun(50.45,30.52)}, {"Ташкент",new Sun(41.31,69.28)}
    };
    public readonly double Latitude, Longitude;
    public Sun(double lat, double lon)
    {
        if (!(Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180))
            throw new ArgumentException("Широта от −90 до 90°, долгота от −180 до 180°.");
        Latitude = lat;
        Longitude = lon;
    }

    public static double Coordinate(string value)
    {
        double n;
        if (!double.TryParse(value.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n))
            throw new ArgumentException("Введите координаты в градусах.");
        return n;
    }

    public int? Minute(DateTime date, int kind)
    {
        const double rad = Math.PI / 180;
        double g = 2 * Math.PI * (date.DayOfYear - 1) / (DateTime.IsLeapYear(date.Year) ? 366 : 365);
        double eq = 229.18 * (.000075 + .001868*Math.Cos(g) - .032077*Math.Sin(g)
            - .014615*Math.Cos(2*g) - .040849*Math.Sin(2*g));
        double dec = .006918 - .399912*Math.Cos(g) + .070257*Math.Sin(g)
            - .006758*Math.Cos(2*g) + .000907*Math.Sin(2*g) - .002697*Math.Cos(3*g) + .00148*Math.Sin(3*g);
        double lat = Latitude * rad;
        double cosine = (Math.Cos(90.833*rad) - Math.Sin(lat)*Math.Sin(dec)) / (Math.Cos(lat)*Math.Cos(dec));
        if (Math.Abs(cosine) > 1) return null;
        double angle = (kind == 1 ? 1 : -1) * Math.Acos(cosine) / rad;
        var utc = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc).AddMinutes(Math.Round(720 - 4*(Longitude+angle) - eq));
        return (int)utc.ToLocalTime().TimeOfDay.TotalMinutes;
    }

    public string Summary(DateTime day)
    {
        int? rise = Minute(day, 1), set = Minute(day, 2);
        return rise.HasValue && set.HasValue ? "Восход " + Schedule.Format(rise.Value) + "   ·   Закат " + Schedule.Format(set.Value)
            : "Нет восхода или заката. Действует резервное время.";
    }
}

sealed partial class Schedule
{
    public Sun Location;
    DateTime cachedDate;
    Point[] cachedPoints;
    Sun cachedLocation;
    public Point[] Resolved(DateTime day)
    {
        if (Location == null) return Day(day).Points;
        day = day.Date;
        if (cachedDate == day && cachedLocation == Location && cachedPoints != null) return cachedPoints;
        // An offset may move a Sunday sunset into Monday. Keep that event's own fade.
        var events = new SortedDictionary<int,Point>();
        for (int d = -1; d <= 1; d++)
        {
            DateTime date = day.AddDays(d);
            var source = Day(date);
            foreach (var p in source.Points)
            {
                int? sun = p.Kind == 0 ? null : Location.Minute(date, p.Kind);
                int minute = d * 1440 + (sun.HasValue ? sun.Value + p.Offset : p.Minute);
                if (minute < 0 || minute >= 1440) continue;
                Point old;
                if (events.TryGetValue(minute, out old) && old.Kind == 0) continue;
                events[minute] = new Point(minute, p.Level, p.Color, p.Kind, p.Offset) { Duration = source.FadeMinutes };
            }
        }
        cachedDate = day;
        cachedLocation = Location;
        return cachedPoints = events.Values.ToArray();
    }

    DateTime Find(DateTime now, bool forward, out Point point)
    {
        for (int d = 0; d <= 8; d++)
        {
            var date = now.Date.AddDays(forward ? d : -d);
            var points = Resolved(date);
            point = forward ? Array.Find(points, x => date.AddMinutes(x.Minute) > now)
                : Array.FindLast(points, x => date.AddMinutes(x.Minute) <= now);
            if (point != null) return date.AddMinutes(point.Minute);
        }
        throw new InvalidOperationException("Нет точек расписания.");
    }

    public int Duration(DateTime now)
    {
        Point p;
        var start = Find(now, false, out p);
        return p.Duration ?? Day(start).FadeMinutes;
    }

    XElement WithLocation(XElement xml)
    {
        if (Location != null) xml.Add(new XAttribute("lat", Location.Latitude), new XAttribute("lon", Location.Longitude));
        return xml;
    }
}
