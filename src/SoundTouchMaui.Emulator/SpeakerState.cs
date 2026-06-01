using SoundTouchMaui.Emulator;
using SoundTouchMaui.Emulator.Models;

public sealed class SpeakerState
{
    public const string DeviceId = "EMULATOR001";

    private readonly object _gate = new();
    private readonly ILogger<SpeakerState> _logger;
    private readonly Dictionary<int, ContentItemModel?> _presets;
    private readonly List<SourceItemModel> _sources;
    private readonly List<RecentModel> _recents;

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
            new SourceItemModel
            {
                Source = "AUX",
                SourceAccount = string.Empty,
                Status = "READY",
                IsLocal = true,
                MultiRoomAllowed = true,
                DisplayName = "AUX IN",
            },
            new SourceItemModel
            {
                Source = "BLUETOOTH",
                SourceAccount = string.Empty,
                Status = "READY",
                IsLocal = true,
                MultiRoomAllowed = true,
                DisplayName = "Bluetooth",
            },
            new SourceItemModel
            {
                Source = "TUNEIN",
                SourceAccount = string.Empty,
                Status = "READY",
                IsLocal = false,
                MultiRoomAllowed = true,
                DisplayName = "TuneIn",
            },
        ];

        _presets = new Dictionary<int, ContentItemModel?>
        {
            [1] = new ContentItemModel
            {
                Source = "TUNEIN",
                Type = "stationurl",
                Location = "/v1/playback/station/s25111",
                SourceAccount = string.Empty,
                IsPresetable = true,
                ItemName = "Radio 538",
                ContainerArt = "http://example.com/radio538.png",
            },
            [2] = new ContentItemModel
            {
                Source = "TUNEIN",
                Type = "stationurl",
                Location = "/v1/playback/station/s6839",
                SourceAccount = string.Empty,
                IsPresetable = true,
                ItemName = "BBC Radio 1",
            },
            [3] = null,
            [4] = null,
            [5] = null,
            [6] = null,
        };

        _recents =
        [
            new RecentModel
            {
                DeviceId = DeviceId,
                UtcTime = 1716000000,
                Id = "1",
                ContentItem = new ContentItemModel
                {
                    Source = "TUNEIN",
                    Type = "stationurl",
                    Location = "/v1/playback/station/s25111",
                    SourceAccount = string.Empty,
                    IsPresetable = true,
                    ItemName = "Radio 538",
                },
            },
        ];

        _nowPlaying = CreateStandbyState();
    }

    public InfoResponse GetInfo()
    {
        return new InfoResponse
        {
            DeviceId = DeviceId,
            Name = "Emulator Speaker",
            Type = "SoundTouch Emulator",
            MargeAccountUUID = "emulator-uuid",
            MargeURL = "http://localhost",
            Components = new ComponentsModel
            {
                Component = new ComponentModel
                {
                    ComponentCategory = "SCM",
                    SoftwareVersion = "1.0.0.0",
                    SerialNumber = DeviceId,
                },
            },
            NetworkInfo = new NetworkInfoModel
            {
                Type = "WIFI",
                MacAddress = "00:11:22:33:44:55",
                IpAddress = "127.0.0.1",
            },
        };
    }

    public NowPlayingResponse GetNowPlaying()
    {
        lock (_gate)
        {
            return BuildNowPlayingResponse(_nowPlaying, includeDeviceId: true);
        }
    }

    public VolumeResponse GetVolume()
    {
        lock (_gate)
        {
            return BuildVolumeResponse(includeDeviceId: true);
        }
    }

    public BassResponse GetBass()
    {
        lock (_gate)
        {
            return BuildBassResponse(includeDeviceId: true);
        }
    }

    public BassCapabilitiesResponse GetBassCapabilities()
    {
        return new BassCapabilitiesResponse
        {
            DeviceId = DeviceId,
            BassAvailable = true,
            BassMin = -9,
            BassMax = 0,
            BassDefault = 0,
        };
    }

    public PresetsResponse GetPresets()
    {
        lock (_gate)
        {
            return new PresetsResponse
            {
                Presets = Enumerable
                    .Range(1, 6)
                    .Where(i => _presets[i] is not null)
                    .Select(i => new PresetModel { Id = i, ContentItem = _presets[i] })
                    .ToList(),
            };
        }
    }

    public SourcesResponse GetSources()
    {
        lock (_gate)
        {
            return new SourcesResponse { DeviceId = DeviceId, SourceItems = _sources.ToList() };
        }
    }

    public RecentsResponse GetRecents()
    {
        lock (_gate)
        {
            return new RecentsResponse { Recents = _recents.ToList() };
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

    public SpeakerUpdate SelectContentItem(ContentItemModel contentItem)
    {
        lock (_gate)
        {
            var normalized = NormalizeContentItem(contentItem);
            _nowPlaying = string.Equals(
                normalized.Source,
                "STANDBY",
                StringComparison.OrdinalIgnoreCase
            )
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

    public SpeakerUpdate StorePreset(int presetId, ContentItemModel contentItem)
    {
        lock (_gate)
        {
            var normalized = NormalizeContentItem(contentItem);
            normalized.IsPresetable = true;
            _presets[presetId] = normalized;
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
                _logger.LogInformation(
                    "Playback toggle ignored because no last active content exists"
                );
                return SpeakerUpdate.None;
            }

            _nowPlaying = _lastActiveNowPlaying with { PlayStatus = "PLAY_STATE" };
            _lastActiveNowPlaying = _nowPlaying;
            _logger.LogInformation("Resumed playback from standby");
            return CreateUpdateLocked(nowPlayingChanged: true);
        }

        var nextStatus = string.Equals(
            _nowPlaying.PlayStatus,
            "PLAY_STATE",
            StringComparison.OrdinalIgnoreCase
        )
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
        if (
            string.Equals(_nowPlaying.Source, "STANDBY", StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                _nowPlaying.PlayStatus,
                "STOP_STATE",
                StringComparison.OrdinalIgnoreCase
            )
        )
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

    private void AddRecentLocked(ContentItemModel contentItem)
    {
        if (string.Equals(contentItem.Source, "STANDBY", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _recents.RemoveAll(existing =>
            string.Equals(
                existing.ContentItem.Source,
                contentItem.Source,
                StringComparison.OrdinalIgnoreCase
            )
            && string.Equals(
                existing.ContentItem.Location,
                contentItem.Location,
                StringComparison.OrdinalIgnoreCase
            )
        );

        _recents.Insert(
            0,
            new RecentModel
            {
                DeviceId = DeviceId,
                UtcTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                Id = Interlocked.Increment(ref _nextRecentId).ToString(),
                ContentItem = contentItem,
            }
        );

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
        bool recentsChanged = false
    )
    {
        return new SpeakerUpdate(
            volumeChanged ? XmlHelper.Serialize(BuildVolumeResponse(includeDeviceId: false)) : null,
            bassChanged ? XmlHelper.Serialize(BuildBassResponse(includeDeviceId: false)) : null,
            nowPlayingChanged
                ? XmlHelper.Serialize(BuildNowPlayingResponse(_nowPlaying, includeDeviceId: false))
                : null,
            presetsChanged ? XmlHelper.Serialize(GetPresets()) : null,
            recentsChanged ? XmlHelper.Serialize(GetRecents()) : null
        );
    }

    private VolumeResponse BuildVolumeResponse(bool includeDeviceId) =>
        new()
        {
            DeviceId = includeDeviceId ? DeviceId : string.Empty,
            TargetVolume = _targetVolume,
            ActualVolume = _actualVolume,
            MuteEnabled = _muteEnabled,
        };

    private BassResponse BuildBassResponse(bool includeDeviceId) =>
        new()
        {
            DeviceId = includeDeviceId ? DeviceId : string.Empty,
            TargetBass = _targetBass,
            ActualBass = _actualBass,
        };

    private static NowPlayingResponse BuildNowPlayingResponse(
        NowPlayingState nowPlaying,
        bool includeDeviceId
    ) =>
        new()
        {
            DeviceId = includeDeviceId ? DeviceId : string.Empty,
            Source = nowPlaying.Source,
            SourceAccount = nowPlaying.SourceAccount,
            ContentItem = nowPlaying.ContentItem,
            Track = nowPlaying.Track,
            Artist = nowPlaying.Artist,
            Album = nowPlaying.Album,
            StationName = nowPlaying.StationName,
            Art = new ArtModel { ArtImageStatus = nowPlaying.ArtImageStatus, Url = nowPlaying.Art },
            PlayStatus = nowPlaying.PlayStatus,
            StreamType = nowPlaying.StreamType,
        };

    private static NowPlayingState CreateStandbyState() =>
        new(
            "STANDBY",
            string.Empty,
            new ContentItemModel { Source = "STANDBY" },
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            "INVALID",
            "STOP_STATE",
            string.Empty
        );

    private static NowPlayingState CreateNowPlayingState(
        ContentItemModel contentItem,
        string playStatus
    )
    {
        return new NowPlayingState(
            contentItem.Source,
            contentItem.SourceAccount,
            contentItem,
            string.Empty,
            string.Empty,
            string.Empty,
            contentItem.ItemName,
            contentItem.ContainerArt ?? string.Empty,
            string.IsNullOrWhiteSpace(contentItem.ContainerArt) ? "INVALID" : "SHOW",
            playStatus,
            string.Empty
        );
    }

    private static ContentItemModel NormalizeContentItem(ContentItemModel contentItem)
    {
        var source = string.IsNullOrWhiteSpace(contentItem.Source)
            ? "UNKNOWN"
            : contentItem.Source.Trim();
        var itemName = string.IsNullOrWhiteSpace(contentItem.ItemName)
            ? source
            : contentItem.ItemName.Trim();
        return new ContentItemModel
        {
            Source = source,
            Type = contentItem.Type?.Trim() ?? string.Empty,
            Location = contentItem.Location?.Trim() ?? string.Empty,
            SourceAccount = contentItem.SourceAccount?.Trim() ?? string.Empty,
            IsPresetable = contentItem.IsPresetable,
            ItemName = itemName,
            ContainerArt = contentItem.ContainerArt?.Trim(),
        };
    }
}

public sealed record SpeakerUpdate(
    string? VolumeXml,
    string? BassXml,
    string? NowPlayingXml,
    string? PresetsXml,
    string? RecentsXml
)
{
    public static SpeakerUpdate None { get; } = new(null, null, null, null, null);

    public bool HasChanges =>
        VolumeXml is not null
        || BassXml is not null
        || NowPlayingXml is not null
        || PresetsXml is not null
        || RecentsXml is not null;
}

public sealed record NowPlayingState(
    string Source,
    string SourceAccount,
    ContentItemModel ContentItem,
    string Track,
    string Artist,
    string Album,
    string StationName,
    string Art,
    string ArtImageStatus,
    string PlayStatus,
    string StreamType
);
