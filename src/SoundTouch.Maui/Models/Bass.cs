using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

[XmlRoot("bass")]
public class Bass
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlElement("targetbass")]
    public int TargetBass { get; set; }

    [XmlElement("actualbass")]
    public int ActualBass { get; set; }
}

[XmlRoot("bassCapabilities")]
public class BassCapabilities
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlElement("bassAvailable")]
    public bool BassAvailable { get; set; }

    [XmlElement("bassMin")]
    public int BassMin { get; set; } = -9;

    [XmlElement("bassMax")]
    public int BassMax { get; set; } = 0;

    [XmlElement("bassDefault")]
    public int BassDefault { get; set; }
}
