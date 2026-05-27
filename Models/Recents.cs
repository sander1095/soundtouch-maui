using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

// /recents returns a flat <recents> list. Each <recent> has a lowercase
// <contentItem> child (unlike /presets which uses ContentItem with a
// capital C). XmlSerializer is case-sensitive, so we point the property
// at the lowercase element name explicitly.
[XmlRoot("recents")]
public class Recents
{
    [XmlElement("recent")]
    public List<Recent> Items { get; set; } = new();
}

public class Recent
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlAttribute("utcTime")]
    public long UtcTime { get; set; }

    [XmlAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [XmlElement("contentItem")]
    public ContentItem? ContentItem { get; set; }
}
