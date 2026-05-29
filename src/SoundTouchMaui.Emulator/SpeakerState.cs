using System.Xml.Linq;

public sealed class SpeakerState
{
    public const string DeviceId = "EMULATOR001";

    private readonly object _gate = new();
    private readonly ILogger<SpeakerState> _logger;
    private readonly Dictionary<int, SpeakerContentItem?> _presets;
    private readonly List<SpeakerSourceItem> _sources;
    private readonly List<RecentEntry> _recents;

    private NowPlayingState _nowPlaying;
    private NowPlayingState? _lastActiveNowPlaying;
    private int _targetVolume = 30;
    private int _actualVolume = 30;
    private int _targetBass;
    private int _actualBass;
    private bool _muteEnabled;
    private int _nextRecentId = 1;

    public SpeakerState(ILogger<SpeakerState> logger)
    {
        _logger = logger;

        _sources =
        [
            new SpeakerSourceItem("AUX", string.Empty, "READY", true, true, "AUX IN"),
            new SpeakerSourceItem("BLUETOOTH", string.Empty, "READY", true, true, "Bluetooth"),
            new SpeakerSourceItem("TUNEIN", string.Empty, "READY", false, true, "TuneIn"),
        ];

        _presets = new Dictionary<int, SpeakerContentItem?>
        {
            [1] = new SpeakerContentItem(
                "TUNEIN",
                "stationurl",
                "/v1/playback/station/s25111",
                string.Empty,
                true,
                "Radio 538",
                "http://example.com/radio538.png"),
            [2] = new SpeakerContentItem(
                "TUNEIN",
                "stationurl",
                "/v1/playback/station/s6839",
                string.Empty,
                true,
                "BBC Radio 1",
                string.Empty),
            [3] = null,
            [4] = null,
            [5] = null,
            [6] = null,
        };

        _recents =
        [
            new RecentEntry(
                "1",
                1716000000,
                new SpeakerContentItem(
                    "TUNEIN",
                    "stationurl",
                    "/v1/playback/station/s25111",
                    string.Empty,
                    true,
                    "Radio 538",
                    string.Empty)),
        ];

        _nowPlaying = CreateStandbyState();
    }

    public string GetInfoXml()
    {
        var xml = new XElement("info",
            new XAttribute("deviceID", DeviceId),
            new XElement("name", "Emulator Speaker"),
            new XElement("type", "SoundTouch Emulator"),
            new XElement("margeAccountUUID", "emulator-uuid"),
            new XElement("margeURL", "http://localhost"),
            new XElement("components",
                new XElement("component",
                    new XElement("componentCategory", "SCM"),
                    new XElement("softwareVersion", "1.0.0.0"),
                    new XElement("serialNumber", DeviceId))),
            new XElement("networkInfo",
                new XAttribute("type", "WIFI"),
                new XElement("macAddress", "00:11:22:33:44:55"),
                new XElement("ipAddress", "127.0.0.1")));

        return Serialize(xml);
    }

    public string GetNowPlayingXml()
    {
        lock (_gate)
        {
            return Serialize(BuildNowPlayingElement(_nowPlaying, includeDeviceId: true));
        }
    }

    public string GetVolumeXml()
    {
        lock (_gate)
        {
            return Serialize(BuildVolumeElement(includeDeviceId: true));
        }
    }

    public string GetBassXml()
    {
        lock (_gate)
        {
            return Serialize(BuildBassElement(includeDeviceId: true));
        }
    }

    public string GetBassCapabilitiesXml()
    {
        var xml = new XElement("bassCapabilities",
            new XAttribute("deviceID", DeviceId),
            new XElement("bassAvailable", true),
            new XElement("bassMin", -9),
            new XElement("bassMax", 0),
            new XElement("bassDefault", 0));

        return Serialize(xml);
    }

    public string GetPresetsXml()
    {
        lock (_gate)
        {
            var xml = new XElement("presets",
                Enumerable.Range(1, 6)
                    .Select(index => _presets[index] is { } preset
                        ? new XElement("preset",
                            new XAttribute("id", index),
                            BuildContentItemElement(preset, "ContentItem"))
                        : null)
                    .Where(element => element is not null));

            return Serialize(xml);
        }
    }

    public string GetSourcesXml()
    {
        lock (_gate)
        {
            var xml = new XElement("sources",
                new XAttribute("deviceID", DeviceId),
                _sources.Select(source =>
                    new XElement("sourceItem",
                        new XAttribute("source", source.Source),
                        new XAttribute("sourceAccount", source.SourceAccount),
                        new XAttribute("status", source.Status),
                        new XAttribute("isLocal", source.IsLocal),
                        new XAttribute("multiroomallowed", source.MultiRoomAllowed),
                        source.DisplayName)));

            return Serialize(xml);
        }
    }

    public string GetRecentsXml()
    {
        lock (_gate)
        {
            var xml = new XElement("recents",
                _recents.Select(recent =>
                    new XElement("recent",
                        new XAttribute("deviceID", DeviceId),
                        new XAttribute("utcTime", recent.UtcTime),
                        new XAttribute("id", recent.Id),
                        BuildContentItemElement(recent.ContentItem, "contentItem"))));

            return Serialize(xml);
        }
    }

    public SpeakerUpdate ApplyKey(string keyState, string keyName)
    {
        if (!string.Equals(keyState, "press", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogDebug("Ignoring key {Key} with state {State}", keyName, keyState);
            return SpeakerUpdate.None;
        }

        lock (_gate)
        {
            _logger.LogInformation("Processing key {Key}", keyName);

            return keyName switch
            {
                "PLAY" or "PAUSE" or "PLAY_PAUSE" => TogglePlaybackLocked(),
                "POWER" => TogglePowerLocked(),
                "STOP" => StopPlaybackLocked(),
                "VOLUME_UP" => ChangeVolumeLocked(5),
                "VOLUME_DOWN" => ChangeVolumeLocked(-5),
                "MUTE" => ToggleMuteLocked(),
                "PRESET_1" => SelectPresetLocked(1),
                "PRESET_2" => SelectPresetLocked(2),
                "PRESET_3" => SelectPresetLocked(3),
                "PRESET_4" => SelectPresetLocked(4),
                "PRESET_5" => SelectPresetLocked(5),
                "PRESET_6" => SelectPresetLocked(6),
                _ => SpeakerUpdate.None,
            };
        }
    }

    public SpeakerUpdate SetVolume(int level)
    {
        lock (_gate)
        {
            var clamped = Math.Clamp(level, 0, 100);
            if (_targetVolume == clamped && _actualVolume == clamped)
            {
                return SpeakerUpdate.None;
            }

            _targetVolume = clamped;
            _actualVolume = clamped;
            _logger.LogInformation("Volume set to {Volume}", clamped);
            return CreateUpdateLocked(volumeChanged: true);
        }
    }

    public SpeakerUpdate SetBass(int level)
    {
        lock (_gate)
        {
            var clamped = Math.Clamp(level, -9, 0);
            if (_targetBass == clamped && _actualBass == clamped)
            {
                return SpeakerUpdate.None;
            }

            _targetBass = clamped;
            _actualBass = clamped;
            _logger.LogInformation("Bass set to {Bass}", clamped);
            return CreateUpdateLocked(bassChanged: true);
        }
    }

    public SpeakerUpdate SelectContentItem(SpeakerContentItem contentItem)
    {
        lock (_gate)
        {
            var normalized = NormalizeContentItem(contentItem);
            _nowPlaying = string.Equals(normalized.Source, "STANDBY", StringComparison.OrdinalIgnoreCase)
                ? CreateStandbyState()
                : CreateNowPlayingState(normalized, "PLAY_STATE");

            if (!string.Equals(_nowPlaying.Source, "STANDBY", StringComparison.OrdinalIgnoreCase))
            {
                _lastActiveNowPlaying = _nowPlaying;
                AddRecentLocked(normalized);
                _logger.LogInformation("Selected source {Source}", normalized.Source);
                return CreateUpdateLocked(nowPlayingChanged: true, recentsChanged: true);
            }

            _logger.LogInformation("Selected standby source");
            return CreateUpdateLocked(nowPlayingChanged: true);
        }
    }

    public SpeakerUpdate StorePreset(int presetId, SpeakerContentItem contentItem)
    {
        lock (_gate)
        {
            _presets[presetId] = NormalizeContentItem(contentItem) with { IsPresetable = true };
            _logger.LogInformation("Stored preset {PresetId}", presetId);
            return CreateUpdateLocked(presetsChanged: true);
        }
    }

    private SpeakerUpdate TogglePlaybackLocked()
    {
        if (string.Equals(_nowPlaying.Source, "STANDBY", StringComparison.OrdinalIgnoreCase))
        {
            if (_lastActiveNowPlaying is null)
            {
                _logger.LogInformation("Playback toggle ignored because no last active content exists");
                return SpeakerUpdate.None;
            }

            _nowPlaying = _lastActiveNowPlaying with { PlayStatus = "PLAY_STATE" };
            _lastActiveNowPlaying = _nowPlaying;
            _logger.LogInformation("Resumed playback from standby");
            return CreateUpdateLocked(nowPlayingChanged: true);
        }

        var nextStatus = string.Equals(_nowPlaying.PlayStatus, "PLAY_STATE", StringComparison.OrdinalIgnoreCase)
            ? "PAUSE_STATE"
            : "PLAY_STATE";

        _nowPlaying = _nowPlaying with { PlayStatus = nextStatus };
        _lastActiveNowPlaying = _nowPlaying;
        _logger.LogInformation("Playback toggled to {PlayStatus}", nextStatus);
        return CreateUpdateLocked(nowPlayingChanged: true);
    }

    private SpeakerUpdate TogglePowerLocked()
    {
        if (string.Equals(_nowPlaying.Source, "STANDBY", StringComparison.OrdinalIgnoreCase))
        {
            if (_lastActiveNowPlaying is null)
            {
                _logger.LogInformation("Power-on ignored because no last active content exists");
                return SpeakerUpdate.None;
            }

            _nowPlaying = _lastActiveNowPlaying with { PlayStatus = "PLAY_STATE" };
            _lastActiveNowPlaying = _nowPlaying;
            _logger.LogInformation("Powered on to source {Source}", _nowPlaying.Source);
            return CreateUpdateLocked(nowPlayingChanged: true);
        }

        _lastActiveNowPlaying = _nowPlaying;
        _nowPlaying = CreateStandbyState();
        _logger.LogInformation("Powered off to standby");
        return CreateUpdateLocked(nowPlayingChanged: true);
    }

    private SpeakerUpdate StopPlaybackLocked()
    {
        if (string.Equals(_nowPlaying.Source, "STANDBY", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(_nowPlaying.PlayStatus, "STOP_STATE", StringComparison.OrdinalIgnoreCase))
        {
            return SpeakerUpdate.None;
        }

        _nowPlaying = _nowPlaying with { PlayStatus = "STOP_STATE" };
        _lastActiveNowPlaying = _nowPlaying;
        _logger.LogInformation("Playback stopped");
        return CreateUpdateLocked(nowPlayingChanged: true);
    }

    private SpeakerUpdate ChangeVolumeLocked(int delta)
    {
        var next = Math.Clamp(_targetVolume + delta, 0, 100);
        if (next == _targetVolume && next == _actualVolume)
        {
            return SpeakerUpdate.None;
        }

        _targetVolume = next;
        _actualVolume = next;
        _logger.LogInformation("Volume changed to {Volume}", next);
        return CreateUpdateLocked(volumeChanged: true);
    }

    private SpeakerUpdate ToggleMuteLocked()
    {
        _muteEnabled = !_muteEnabled;
        _logger.LogInformation("Mute changed to {MuteEnabled}", _muteEnabled);
        return CreateUpdateLocked(volumeChanged: true);
    }

    private SpeakerUpdate SelectPresetLocked(int presetId)
    {
        if (_presets[presetId] is not { } preset)
        {
            _logger.LogInformation("Preset {PresetId} is empty", presetId);
            return SpeakerUpdate.None;
        }

        _nowPlaying = CreateNowPlayingState(preset, "PLAY_STATE");
        _lastActiveNowPlaying = _nowPlaying;
        AddRecentLocked(preset);
        _logger.LogInformation("Preset {PresetId} loaded", presetId);
        return CreateUpdateLocked(nowPlayingChanged: true, recentsChanged: true);
    }

    private void AddRecentLocked(SpeakerContentItem contentItem)
    {
        if (string.Equals(contentItem.Source, "STANDBY", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _recents.RemoveAll(existing =>
            string.Equals(existing.ContentItem.Source, contentItem.Source, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.ContentItem.Location, contentItem.Location, StringComparison.OrdinalIgnoreCase));

        _recents.Insert(0, new RecentEntry(
            Interlocked.Increment(ref _nextRecentId).ToString(),
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            contentItem));

        if (_recents.Count > 10)
        {
            _recents.RemoveRange(10, _recents.Count - 10);
        }
    }

    private SpeakerUpdate CreateUpdateLocked(
        bool volumeChanged = false,
        bool bassChanged = false,
        bool nowPlayingChanged = false,
        bool presetsChanged = false,
        bool recentsChanged = false)
    {
        return new SpeakerUpdate(
            volumeChanged ? Serialize(BuildVolumeElement(includeDeviceId: false)) : null,
            bassChanged ? Serialize(BuildBassElement(includeDeviceId: false)) : null,
            nowPlayingChanged ? Serialize(BuildNowPlayingElement(_nowPlaying, includeDeviceId: false)) : null,
            presetsChanged ? GetPresetsXml() : null,
            recentsChanged ? GetRecentsXml() : null);
    }

    private XElement BuildVolumeElement(bool includeDeviceId)
        => new XElement("volume",
            includeDeviceId ? new XAttribute("deviceID", DeviceId) : null,
            new XElement("targetvolume", _targetVolume),
            new XElement("actualvolume", _actualVolume),
            new XElement("muteenabled", _muteEnabled));

    private XElement BuildBassElement(bool includeDeviceId)
        => new XElement("bass",
            includeDeviceId ? new XAttribute("deviceID", DeviceId) : null,
            new XElement("targetbass", _targetBass),
            new XElement("actualbass", _actualBass));

    private static XElement BuildNowPlayingElement(NowPlayingState nowPlaying, bool includeDeviceId)
        => new XElement("nowPlaying",
            includeDeviceId ? new XAttribute("deviceID", DeviceId) : null,
            new XAttribute("source", nowPlaying.Source),
            new XAttribute("sourceAccount", nowPlaying.SourceAccount),
            BuildContentItemElement(nowPlaying.ContentItem, "ContentItem"),
            new XElement("track", nowPlaying.Track),
            new XElement("artist", nowPlaying.Artist),
            new XElement("album", nowPlaying.Album),
            new XElement("stationName", nowPlaying.StationName),
            new XElement("art",
                new XAttribute("artImageStatus", nowPlaying.ArtImageStatus),
                nowPlaying.Art),
            new XElement("playStatus", nowPlaying.PlayStatus),
            new XElement("streamType", nowPlaying.StreamType));

    private static XElement BuildContentItemElement(SpeakerContentItem contentItem, string elementName)
    {
        var element = new XElement(elementName,
            new XAttribute("source", contentItem.Source),
            new XAttribute("type", contentItem.Type),
            new XAttribute("location", contentItem.Location),
            new XAttribute("sourceAccount", contentItem.SourceAccount),
            new XAttribute("isPresetable", contentItem.IsPresetable),
            new XElement("itemName", contentItem.ItemName));

        if (!string.IsNullOrWhiteSpace(contentItem.ContainerArt))
        {
            element.Add(new XElement("containerArt", contentItem.ContainerArt));
        }

        return element;
    }

    private static SpeakerContentItem NormalizeContentItem(SpeakerContentItem contentItem)
    {
        var source = string.IsNullOrWhiteSpace(contentItem.Source) ? "UNKNOWN" : contentItem.Source.Trim();
        var itemName = string.IsNullOrWhiteSpace(contentItem.ItemName) ? source : contentItem.ItemName.Trim();
        return contentItem with
        {
            Source = source,
            Type = contentItem.Type?.Trim() ?? string.Empty,
            Location = contentItem.Location?.Trim() ?? string.Empty,
            SourceAccount = contentItem.SourceAccount?.Trim() ?? string.Empty,
            ItemName = itemName,
            ContainerArt = contentItem.ContainerArt?.Trim() ?? string.Empty,
        };
    }

    private static NowPlayingState CreateStandbyState()
        => new(
            "STANDBY",
            string.Empty,
            new SpeakerContentItem("STANDBY", string.Empty, string.Empty, string.Empty, false, string.Empty, string.Empty),
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            "INVALID",
            "STOP_STATE",
            string.Empty);

    private static NowPlayingState CreateNowPlayingState(SpeakerContentItem contentItem, string playStatus)
    {
        var stationName = contentItem.ItemName;
        return new NowPlayingState(
            contentItem.Source,
            contentItem.SourceAccount,
            contentItem,
            string.Empty,
            string.Empty,
            string.Empty,
            stationName,
            contentItem.ContainerArt,
            string.IsNullOrWhiteSpace(contentItem.ContainerArt) ? "INVALID" : "SHOW",
            playStatus,
            string.Empty);
    }

    private static string Serialize(XElement element)
        => element.ToString(SaveOptions.DisableFormatting);
}

public sealed record SpeakerUpdate(
    string? VolumeXml,
    string? BassXml,
    string? NowPlayingXml,
    string? PresetsXml,
    string? RecentsXml)
{
    public static SpeakerUpdate None { get; } = new(null, null, null, null, null);

    public bool HasChanges =>
        VolumeXml is not null ||
        BassXml is not null ||
        NowPlayingXml is not null ||
        PresetsXml is not null ||
        RecentsXml is not null;
}

public sealed record SpeakerContentItem(
    string Source,
    string Type,
    string Location,
    string SourceAccount,
    bool IsPresetable,
    string ItemName,
    string ContainerArt)
{
    public static SpeakerContentItem FromElement(XElement element)
    {
        bool.TryParse((string?)element.Attribute("isPresetable"), out var isPresetable);

        return new SpeakerContentItem(
            (string?)element.Attribute("source") ?? string.Empty,
            (string?)element.Attribute("type") ?? string.Empty,
            (string?)element.Attribute("location") ?? string.Empty,
            (string?)element.Attribute("sourceAccount") ?? string.Empty,
            isPresetable,
            (string?)element.Element("itemName") ?? string.Empty,
            (string?)element.Element("containerArt") ?? string.Empty);
    }
}

public sealed record SpeakerSourceItem(
    string Source,
    string SourceAccount,
    string Status,
    bool IsLocal,
    bool MultiRoomAllowed,
    string DisplayName);

public sealed record RecentEntry(string Id, long UtcTime, SpeakerContentItem ContentItem);

public sealed record NowPlayingState(
    string Source,
    string SourceAccount,
    SpeakerContentItem ContentItem,
    string Track,
    string Artist,
    string Album,
    string StationName,
    string Art,
    string ArtImageStatus,
    string PlayStatus,
    string StreamType);
