using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

// The active preferences remain at the root for 1.7 compatibility.
// Each inactive slot contains just one plain, portable Luma configuration.
sealed class MonitorBook
{
    readonly XElement slots;
    public string Id { get { return (string)slots.Attribute("active"); } }
    public string Alias { get { return (string)slots.Attribute("alias") ?? ""; } }
    public string Model { get { return (string)slots.Attribute("model"); } }
    public string Name { get { return (string)slots.Attribute("name"); } }
    public bool LegacyRates { get { return Id != null && Id == (string)slots.Attribute("legacy"); } }

    public MonitorBook(XElement root)
    {
        slots = root == null || root.Element("displays") == null ? new XElement("displays") :
            new XElement(root.Element("displays"));
    }

    public XElement Xml() { return new XElement(slots); }

    XElement Find(string key)
    {
        return slots.Elements("screen").FirstOrDefault(e => (string)e.Attribute("id") == key);
    }

    public Preferences For(string id)
    {
        var element = Find(id);
        return element == null ? null : Preferences.ReadXml(element.Element("luma"));
    }

    public string Title(MonitorTarget target)
    {
        var entry = Find(target.Id);
        string alias = Id == target.Id ? Alias : entry == null ? "" : (string)entry.Attribute("alias");
        return string.IsNullOrWhiteSpace(alias) ? target.Name : alias;
    }

    public void Rename(string text)
    {
        slots.SetAttributeValue("alias", text.Trim());
    }

    public MonitorTarget Resolve(MonitorTarget[] devices)
    {
        if (Id == null) return MonitorTarget.Default(devices);
        return devices.FirstOrDefault(x => x.Id == Id && !x.Mirrored) ??
            new MonitorTarget(Id, "", Model ?? "", Name ?? "Экран отключён", false);
    }

    public void Bind(MonitorTarget target, bool legacy)
    {
        slots.SetAttributeValue("active", target.Id);
        slots.SetAttributeValue("model", target.Model);
        slots.SetAttributeValue("name", target.Name);
        if (legacy && target.Extended) slots.SetAttributeValue("legacy", target.Id);
    }

    public void ReserveLegacy(Preferences old)
    {
        slots.Add(new XElement("screen", new XAttribute("id", "legacy-msi"), old.ToXml()));
    }

    public Preferences Select(MonitorTarget next, Preferences active)
    {
        if (Id == next.Id) return active;
        var slot = Find(next.Id);
        bool legacy = next.Extended && slot == null && Find("legacy-msi") != null;
        if (legacy) slot = Find("legacy-msi");
        var prefs = slot == null ? new Preferences() : Preferences.ReadXml(slot.Element("luma"));
        string alias = slot == null ? "" : (string)slot.Attribute("alias") ?? "";
        if (slot != null) slot.Remove();
        if (Id != null)
            slots.Add(new XElement("screen", new XAttribute("id", Id), new XAttribute("alias", Alias), active.ToXml()));
        // Appearance and update frequency belong to the app. Hardware rules belong to a display.
        prefs.Look = active.Look.Copy();
        prefs.Extra.Hours = active.Extra.Hours;
        prefs.Smart.Global(active.Smart);
        prefs.Next.Dial=active.Next.Dial;
        prefs.Next.Palette=active.Next.Palette;
        prefs.Tools.CopyGlobal(active.Tools);
        Bind(next, legacy);
        Rename(alias);
        return prefs;
    }

    public static XElement Portable(XElement root, string id)
    {
        var book = new MonitorBook(root);
        if (id != null && book.Id != null && book.Id != id)
        {
            var stored = book.Find(id);
            if (stored == null) throw new InvalidDataException("Для этого экрана нет копии.");
            return new XElement(stored.Element("luma"));
        }
        root.Elements("displays").Remove();
        return root;
    }
}
