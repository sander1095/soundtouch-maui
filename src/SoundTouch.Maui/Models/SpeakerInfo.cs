using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

[XmlRoot("info")]
public class SpeakerInfo
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlElement("name")]
    public string Name { get; set; } = string.Empty;

    [XmlElement("type")]
    public string Type { get; set; } = string.Empty;

    [XmlElement("margeAccountUUID")]
    public string MargeAccountUUID { get; set; } = string.Empty;

    [XmlElement("margeURL")]
    public string MargeURL { get; set; } = string.Empty;

    [XmlArray("components")]
    [XmlArrayItem("component")]
    public List<SpeakerComponent> Components { get; set; } = new();

    [XmlElement("networkInfo")]
    public List<SpeakerNetworkInfo> NetworkInfo { get; set; } = new();
}

public class SpeakerComponent
{
    [XmlElement("componentCategory")]
    public string Category { get; set; } = string.Empty;

    [XmlElement("softwareVersion")]
    public string SoftwareVersion { get; set; } = string.Empty;

    [XmlElement("serialNumber")]
    public string SerialNumber { get; set; } = string.Empty;
}

public class SpeakerNetworkInfo
{
    [XmlAttribute("type")]
    public string Type { get; set; } = string.Empty;

    [XmlElement("macAddress")]
    public string MacAddress { get; set; } = string.Empty;

    [XmlElement("ipAddress")]
    public string IpAddress { get; set; } = string.Empty;
}
