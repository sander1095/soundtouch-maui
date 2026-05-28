using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

[XmlRoot("presets")]
public class Presets
{
    [XmlElement("preset")]
    public List<Preset> PresetList { get; set; } = new();
}

public class Preset
{
    [XmlAttribute("id")]
    public int Id { get; set; }

    [XmlElement("ContentItem")]
    public ContentItem? ContentItem { get; set; }
}
