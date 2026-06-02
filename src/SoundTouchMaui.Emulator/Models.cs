using System.Xml.Serialization;

namespace SoundTouchMaui.Emulator.Models;

/// <summary>
/// A playable content item (station, playlist, source).
/// </summary>
[XmlRoot("ContentItem")]
public class ContentItemModel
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
    public string? ContainerArt { get; set; }

    public bool ShouldSerializeContainerArt() => !string.IsNullOrWhiteSpace(ContainerArt);
}

/// <summary>
/// Speaker identity, firmware, and network information.
/// </summary>
[XmlRoot("info")]
public class InfoResponse
{
    [XmlAttribute("deviceID")]
    public string DeviceId { get; set; } = string.Empty;

    [XmlElement("name")]
    public string Name { get; set; } = string.Empty;

    [XmlElement("type")]
    public string Type { get; set; } = string.Empty;

    [XmlElement("margeAccountUUID")]
    public string MargeAccountUUID { get; set; } = string.Empty;

    [XmlElement("margeURL")]
    public string MargeURL { get; set; } = string.Empty;

    [XmlElement("components")]
    public ComponentsModel Components { get; set; } = new();

    [XmlElement("networkInfo")]
    public NetworkInfoModel NetworkInfo { get; set; } = new();
}

public class ComponentsModel
{
    [XmlElement("component")]
    public ComponentModel Component { get; set; } = new();
}

public class ComponentModel
{
    [XmlElement("componentCategory")]
    public string ComponentCategory { get; set; } = string.Empty;

    [XmlElement("softwareVersion")]
    public string SoftwareVersion { get; set; } = string.Empty;

    [XmlElement("serialNumber")]
    public string SerialNumber { get; set; } = string.Empty;
}

public class NetworkInfoModel
{
    [XmlAttribute("type")]
    public string Type { get; set; } = string.Empty;

    [XmlElement("macAddress")]
    public string MacAddress { get; set; } = string.Empty;

    [XmlElement("ipAddress")]
    public string IpAddress { get; set; } = string.Empty;
}

/// <summary>
/// Current playback state.
/// </summary>
[XmlRoot("nowPlaying")]
public class NowPlayingResponse
{
    [XmlAttribute("deviceID")]
    public string DeviceId { get; set; } = string.Empty;

    [XmlAttribute("source")]
    public string Source { get; set; } = string.Empty;

    [XmlAttribute("sourceAccount")]
    public string SourceAccount { get; set; } = string.Empty;

    [XmlElement("ContentItem")]
    public ContentItemModel ContentItem { get; set; } = new();

    [XmlElement("track")]
    public string Track { get; set; } = string.Empty;

    [XmlElement("artist")]
    public string Artist { get; set; } = string.Empty;

    [XmlElement("album")]
    public string Album { get; set; } = string.Empty;

    [XmlElement("stationName")]
    public string StationName { get; set; } = string.Empty;

    [XmlElement("art")]
    public ArtModel Art { get; set; } = new();

    [XmlElement("playStatus")]
    public string PlayStatus { get; set; } = string.Empty;

    [XmlElement("streamType")]
    public string StreamType { get; set; } = string.Empty;
}

public class ArtModel
{
    [XmlAttribute("artImageStatus")]
    public string ArtImageStatus { get; set; } = string.Empty;

    [XmlText]
    public string Url { get; set; } = string.Empty;
}

/// <summary>
/// Current volume state.
/// </summary>
[XmlRoot("volume")]
public class VolumeResponse
{
    [XmlAttribute("deviceID")]
    public string DeviceId { get; set; } = string.Empty;

    [XmlElement("targetvolume")]
    public int TargetVolume { get; set; }

    [XmlElement("actualvolume")]
    public int ActualVolume { get; set; }

    [XmlElement("muteenabled")]
    public bool MuteEnabled { get; set; }

    public bool ShouldSerializeDeviceId() => !string.IsNullOrEmpty(DeviceId);
}

/// <summary>
/// Current bass state.
/// </summary>
[XmlRoot("bass")]
public class BassResponse
{
    [XmlAttribute("deviceID")]
    public string DeviceId { get; set; } = string.Empty;

    [XmlElement("targetbass")]
    public int TargetBass { get; set; }

    [XmlElement("actualbass")]
    public int ActualBass { get; set; }

    public bool ShouldSerializeDeviceId() => !string.IsNullOrEmpty(DeviceId);
}

/// <summary>
/// Bass range and availability.
/// </summary>
[XmlRoot("bassCapabilities")]
public class BassCapabilitiesResponse
{
    [XmlAttribute("deviceID")]
    public string DeviceId { get; set; } = string.Empty;

    [XmlElement("bassAvailable")]
    public bool BassAvailable { get; set; }

    [XmlElement("bassMin")]
    public int BassMin { get; set; }

    [XmlElement("bassMax")]
    public int BassMax { get; set; }

    [XmlElement("bassDefault")]
    public int BassDefault { get; set; }
}

/// <summary>
/// The 6 speaker preset slots.
/// </summary>
[XmlRoot("presets")]
public class PresetsResponse
{
    [XmlElement("preset")]
    public List<PresetModel> Presets { get; set; } = [];
}

public class PresetModel
{
    [XmlAttribute("id")]
    public int Id { get; set; }

    [XmlElement("ContentItem")]
    public ContentItemModel? ContentItem { get; set; }
}

/// <summary>
/// Available input sources.
/// </summary>
[XmlRoot("sources")]
public class SourcesResponse
{
    [XmlAttribute("deviceID")]
    public string DeviceId { get; set; } = string.Empty;

    [XmlElement("sourceItem")]
    public List<SourceItemModel> SourceItems { get; set; } = [];
}

public class SourceItemModel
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
    public bool MultiRoomAllowed { get; set; }

    [XmlText]
    public string DisplayName { get; set; } = string.Empty;
}

/// <summary>
/// Recently played items.
/// </summary>
[XmlRoot("recents")]
public class RecentsResponse
{
    [XmlElement("recent")]
    public List<RecentModel> Recents { get; set; } = [];
}

public class RecentModel
{
    [XmlAttribute("deviceID")]
    public string DeviceId { get; set; } = string.Empty;

    [XmlAttribute("utcTime")]
    public long UtcTime { get; set; }

    [XmlAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [XmlElement("contentItem")]
    public ContentItemModel ContentItem { get; set; } = new();
}

/// <summary>
/// Key press command. Element text is the key name (PLAY, PAUSE, VOLUME_UP, etc.).
/// </summary>
[XmlRoot("key")]
public class KeyRequest
{
    [XmlAttribute("state")]
    public string State { get; set; } = string.Empty;

    [XmlAttribute("sender")]
    public string Sender { get; set; } = string.Empty;

    [XmlText]
    public string Value { get; set; } = string.Empty;
}

/// <summary>
/// Volume set command. Element text is the target volume (0-100).
/// </summary>
[XmlRoot("volume")]
public class VolumeSetRequest
{
    [XmlText]
    public int Value { get; set; }
}

/// <summary>
/// Bass set command. Element text is the target bass level (-9 to 0).
/// </summary>
[XmlRoot("bass")]
public class BassSetRequest
{
    [XmlText]
    public int Value { get; set; }
}

/// <summary>
/// Store a content item into a preset slot.
/// </summary>
[XmlRoot("preset")]
public class PresetStoreRequest
{
    [XmlAttribute("id")]
    public int Id { get; set; }

    [XmlElement("ContentItem")]
    public ContentItemModel? ContentItem { get; set; }
}
