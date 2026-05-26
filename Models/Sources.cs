using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

[XmlRoot("sources")]
public class Sources
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlElement("sourceItem")]
    public List<SourceItem> SourceList { get; set; } = new();
}

public class SourceItem
{
    [XmlAttribute("source")]
    public string Source { get; set; } = string.Empty;

    [XmlAttribute("sourceAccount")]
    public string SourceAccount { get; set; } = string.Empty;

    [XmlAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [XmlAttribute("isLocal")]
    public bool IsLocal { get; set; }

    [XmlAttribute("multiroomallowed")]
    public bool MultiroomAllowed { get; set; }

    [XmlText]
    public string Name { get; set; } = string.Empty;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Source : Name;

    public bool IsReady => string.Equals(Status, "READY", StringComparison.OrdinalIgnoreCase);
}
