using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

[XmlRoot("volume")]
public class Volume
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlElement("targetvolume")]
    public int TargetVolume { get; set; }

    [XmlElement("actualvolume")]
    public int ActualVolume { get; set; }

    [XmlElement("muteenabled")]
    public bool MuteEnabled { get; set; }
}
