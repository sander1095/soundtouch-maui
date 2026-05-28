using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

[XmlRoot("nowPlaying")]
public class NowPlaying
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlAttribute("source")]
    public string Source { get; set; } = string.Empty;

    [XmlAttribute("sourceAccount")]
    public string SourceAccount { get; set; } = string.Empty;

    [XmlElement("ContentItem")]
    public ContentItem? ContentItem { get; set; }

    [XmlElement("track")]
    public string Track { get; set; } = string.Empty;

    [XmlElement("artist")]
    public string Artist { get; set; } = string.Empty;

    [XmlElement("album")]
    public string Album { get; set; } = string.Empty;

    [XmlElement("stationName")]
    public string StationName { get; set; } = string.Empty;

    [XmlElement("description")]
    public string Description { get; set; } = string.Empty;

    [XmlElement("art")]
    public Art? Art { get; set; }

    [XmlElement("playStatus")]
    public string PlayStatus { get; set; } = string.Empty;

    [XmlElement("streamType")]
    public string StreamType { get; set; } = string.Empty;

    [XmlElement("trackID")]
    public string TrackID { get; set; } = string.Empty;

    [XmlElement("genre")]
    public string Genre { get; set; } = string.Empty;

    [XmlElement("time")]
    public TimeInfo? Time { get; set; }

    [XmlElement("connectionStatusInfo")]
    public ConnectionStatusInfo? ConnectionStatusInfo { get; set; }

    public bool IsStandby => string.Equals(Source, "STANDBY", StringComparison.OrdinalIgnoreCase);
}

public class ContentItem
{
    [XmlAttribute("source")]
    public string Source { get; set; } = string.Empty;

    [XmlAttribute("type")]
    public string Type { get; set; } = string.Empty;

    [XmlAttribute("location")]
    public string Location { get; set; } = string.Empty;

    [XmlAttribute("sourceAccount")]
    public string SourceAccount { get; set; } = string.Empty;

    [XmlAttribute("isPresetable")]
    public bool IsPresetable { get; set; }

    [XmlElement("itemName")]
    public string ItemName { get; set; } = string.Empty;

    [XmlElement("containerArt")]
    public string ContainerArt { get; set; } = string.Empty;
}

public class Art
{
    [XmlAttribute("artImageStatus")]
    public string ArtImageStatus { get; set; } = string.Empty;

    [XmlText]
    public string Url { get; set; } = string.Empty;
}

public class TimeInfo
{
    [XmlAttribute("total")]
    public int Total { get; set; }

    [XmlText]
    public int Elapsed { get; set; }
}

public class ConnectionStatusInfo
{
    [XmlAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [XmlAttribute("deviceName")]
    public string DeviceName { get; set; } = string.Empty;
}
