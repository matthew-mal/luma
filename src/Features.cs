using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

// Only declarative settings are portable. Pairings, activity and learned data stay on this PC.
sealed class Features
{
    public bool Dial, Learn, Adapt, Palette;
    public readonly List<Condition> Conditions = new List<Condition>();
    public readonly List<ImagePreset> Images = new List<ImagePreset>();

    public XElement Xml()
    {
        return new XElement("features",new XAttribute("dial",Dial),new XAttribute("learn",Learn),
            new XAttribute("adapt",Adapt),new XAttribute("palette",Palette),
            Conditions.Select(c=>c.Xml()), Images.Select(p=>p.Xml()));
    }

    public static Features Read(XElement x, List<Profile> profiles)
    {
        var f = new Features();
        if (x == null) return f;
        f.Dial = (string)x.Attribute("dial")=="true";
        f.Palette = (string)x.Attribute("palette")=="true";
        f.Learn = (string)x.Attribute("learn")=="true";
        f.Adapt = f.Learn && (string)x.Attribute("adapt")=="true";
        foreach (var row in x.Elements("if").Take(24))
        {
            var c = Condition.Read(row,profiles);
            if (c != null) f.Conditions.Add(c);
        }
        foreach (var row in x.Elements("image").Take(12))
        {
            var preset = ImagePreset.Read(row);
            if (preset != null) f.Images.Add(preset);
        }
        return f;
    }
}

sealed class ImagePreset
{
    public string Name;
    public int[] Values;
    public XElement Xml()
    {
        return new XElement("image",new XAttribute("name",Name),Values.Select(n=>new XElement("value",n)));
    }
    public static ImagePreset Read(XElement x)
    {
        var name = (string)x.Attribute("name");
        var values = x.Elements("value").Select(v=>{int n;return int.TryParse(v.Value,out n)?n:-1;}).ToArray();
        if (string.IsNullOrWhiteSpace(name) || name.Length>24 || values.Length!=5 || values.Any(n=>n<0 || n>100) || values[4]>5) return null;
        return new ImagePreset { Name=name,Values=values };
    }
}

sealed class Scene
{
    public int Contrast=-1, Shade=-1;
    public bool Silent, Rest, All;
    public XElement Xml()
    {
        return new XElement("scene",new XAttribute("contrast",Contrast),new XAttribute("shade",Shade),
            new XAttribute("silent",Silent),new XAttribute("rest",Rest),new XAttribute("all",All));
    }
    public static Scene Read(XElement x)
    {
        if (x==null) return null;
        return new Scene { Contrast=Preferences.Number(x,"contrast",-1,100,-1),
            Shade=Preferences.Number(x,"shade",-1,80,-1), Silent=(string)x.Attribute("silent")=="true",
            Rest=(string)x.Attribute("rest")=="true", All=(string)x.Attribute("all")=="true" };
    }
}
