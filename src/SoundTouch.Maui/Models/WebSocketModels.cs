using System.Xml.Serialization;

namespace SoundTouchMaui.Models;

/// <summary>
/// Represents the root &lt;updates&gt; element pushed by the speaker's WebSocket
/// on port 8080 (gabbo subprotocol). Each message carries one or more
/// typed child elements indicating what changed.
/// </summary>
[XmlRoot("updates")]
public class SpeakerUpdates
{
    [XmlAttribute("deviceID")]
    public string DeviceID { get; set; } = string.Empty;

    [XmlElement("volumeUpdated")]
    public VolumeUpdated? VolumeUpdated { get; set; }

    [XmlElement("nowPlayingUpdated")]
    public NowPlayingUpdated? NowPlayingUpdated { get; set; }

    [XmlElement("bassUpdated")]
    public BassUpdated? BassUpdated { get; set; }

    [XmlElement("presetsUpdated")]
    public PresetsUpdated? PresetsUpdated { get; set; }

    [XmlElement("connectionStateUpdated")]
    public ConnectionStateUpdated? ConnectionStateUpdated { get; set; }

    [XmlElement("recentsUpdated")]
    public RecentsUpdated? RecentsUpdated { get; set; }
}

public class VolumeUpdated
{
    [XmlElement("volume")]
    public Volume? Volume { get; set; }
}

public class NowPlayingUpdated
{
    [XmlElement("nowPlaying")]
    public NowPlaying? NowPlaying { get; set; }
}

public class BassUpdated
{
    [XmlElement("bass")]
    public Bass? Bass { get; set; }
}

public class PresetsUpdated
{
    [XmlElement("presets")]
    public Presets? Presets { get; set; }
}

public class ConnectionStateUpdated
{
    [XmlElement("connectionState")]
    public ConnectionState? ConnectionState { get; set; }
}

public class ConnectionState
{
    [XmlAttribute("state")]
    public string State { get; set; } = string.Empty;

    [XmlAttribute("signal")]
    public string Signal { get; set; } = string.Empty;
}

public class RecentsUpdated
{
    [XmlElement("recents")]
    public Recents? Recents { get; set; }
}
