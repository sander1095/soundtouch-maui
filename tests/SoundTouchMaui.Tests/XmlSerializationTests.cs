using System.Xml.Serialization;
using SoundTouchMaui.Models;

namespace SoundTouchMaui.Tests;

public class XmlSerializationTests
{
    [Fact]
    public void SpeakerInfo_ShouldDeserialize_AndRoundTrip()
    {
        const string xml = """
            <info deviceID="AA:BB:CC:DD:EE:FF">
              <name>Living Room</name>
              <type>SoundTouch 20</type>
              <margeAccountUUID>12345678-1234-1234-1234-123456789abc</margeAccountUUID>
              <margeURL>https://marge.bose.com/endpoint</margeURL>
              <components>
                <component>
                  <componentCategory>product</componentCategory>
                  <softwareVersion>27.0.0</softwareVersion>
                  <serialNumber>1234567890</serialNumber>
                </component>
              </components>
              <networkInfo type="wifi">
                <macAddress>AA:BB:CC:DD:EE:FF</macAddress>
                <ipAddress>192.0.2.10</ipAddress>
              </networkInfo>
            </info>
            """;

        var result = RoundTrip<SpeakerInfo>(xml);

        Assert.Equal("AA:BB:CC:DD:EE:FF", result.DeviceID);
        Assert.Equal("Living Room", result.Name);
        Assert.Single(result.Components);
        Assert.Single(result.NetworkInfo);
    }

    [Fact]
    public void NowPlaying_ShouldDeserialize_AndRoundTrip()
    {
        const string xml = """
            <nowPlaying deviceID="AA:BB:CC:DD:EE:FF" source="SPOTIFY" sourceAccount="abc123">
              <ContentItem source="SPOTIFY" type="track" location="spotify:track:xyz" sourceAccount="abc123" isPresetable="true">
                <itemName>My Track</itemName>
                <containerArt>https://i.scdn.co/image/album</containerArt>
              </ContentItem>
              <track>My Track</track>
              <artist>My Artist</artist>
              <album>My Album</album>
              <stationName />
              <description>Spotify</description>
              <art artImageStatus="IMAGE_PRESENT">https://i.scdn.co/image/cover</art>
              <playStatus>PLAY_STATE</playStatus>
              <streamType>BUFFERED_STREAM</streamType>
              <trackID>42</trackID>
              <genre>Pop</genre>
              <time total="212">31</time>
              <connectionStatusInfo status="CONNECTED" deviceName="iPhone" />
            </nowPlaying>
            """;

        var result = RoundTrip<NowPlaying>(xml);

        Assert.Equal("SPOTIFY", result.Source);
        Assert.Equal("My Track", result.Track);
        Assert.Equal(212, result.Time?.Total);
        Assert.Equal(31, result.Time?.Elapsed);
    }

    [Fact]
    public void Volume_ShouldDeserialize_AndRoundTrip()
    {
        const string xml = """
            <volume deviceID="AA:BB:CC:DD:EE:FF">
              <targetvolume>35</targetvolume>
              <actualvolume>34</actualvolume>
              <muteenabled>false</muteenabled>
            </volume>
            """;

        var result = RoundTrip<Volume>(xml);

        Assert.Equal(35, result.TargetVolume);
        Assert.Equal(34, result.ActualVolume);
        Assert.False(result.MuteEnabled);
    }

    [Fact]
    public void Bass_ShouldDeserialize_AndRoundTrip()
    {
        const string xml = """
            <bass deviceID="AA:BB:CC:DD:EE:FF">
              <targetbass>-9</targetbass>
              <actualbass>-9</actualbass>
            </bass>
            """;

        var result = RoundTrip<Bass>(xml);

        Assert.Equal(-9, result.TargetBass);
        Assert.Equal(-9, result.ActualBass);
    }

    [Fact]
    public void BassCapabilities_ShouldDeserialize_AndRoundTrip()
    {
        const string xml = """
            <bassCapabilities deviceID="AA:BB:CC:DD:EE:FF">
              <bassAvailable>true</bassAvailable>
              <bassMin>-9</bassMin>
              <bassMax>0</bassMax>
              <bassDefault>0</bassDefault>
            </bassCapabilities>
            """;

        var result = RoundTrip<BassCapabilities>(xml);

        Assert.True(result.BassAvailable);
        Assert.Equal(-9, result.BassMin);
        Assert.Equal(0, result.BassMax);
        Assert.Equal(0, result.BassDefault);
    }

    [Fact]
    public void Presets_ShouldDeserialize_AndRoundTrip()
    {
        const string xml = """
            <presets>
              <preset id="1">
                <ContentItem source="INTERNET_RADIO" type="stationurl" location="http://stream.example" sourceAccount="" isPresetable="true">
                  <itemName>Jazz FM</itemName>
                  <containerArt>https://example.com/jazz.png</containerArt>
                </ContentItem>
              </preset>
            </presets>
            """;

        var result = RoundTrip<Presets>(xml);

        Assert.Single(result.PresetList);
        Assert.Equal(1, result.PresetList[0].Id);
        Assert.Equal("Jazz FM", result.PresetList[0].ContentItem?.ItemName);
    }

    [Fact]
    public void Sources_ShouldDeserialize_AndRoundTrip()
    {
        const string xml = """
            <sources deviceID="AA:BB:CC:DD:EE:FF">
              <sourceItem source="AUX" sourceAccount="" status="READY" isLocal="true" multiroomallowed="true">Auxiliary</sourceItem>
              <sourceItem source="BLUETOOTH" sourceAccount="" status="UNAVAILABLE" isLocal="true" multiroomallowed="false" />
            </sources>
            """;

        var result = RoundTrip<Sources>(xml);

        Assert.Equal("AA:BB:CC:DD:EE:FF", result.DeviceID);
        Assert.Equal(2, result.SourceList.Count);
        Assert.Equal("Auxiliary", result.SourceList[0].DisplayName);
        Assert.Equal("BLUETOOTH", result.SourceList[1].DisplayName);
    }

    private static T RoundTrip<T>(string xml)
    {
        var serializer = new XmlSerializer(typeof(T));
        using var reader = new StringReader(xml);
        var first = Assert.IsType<T>(serializer.Deserialize(reader));

        using var writer = new StringWriter();
        serializer.Serialize(writer, first);

        using var secondReader = new StringReader(writer.ToString());
        return Assert.IsType<T>(serializer.Deserialize(secondReader));
    }

    [Fact]
    public void SpeakerUpdates_VolumeUpdated_ShouldDeserialize()
    {
        const string xml = """
            <updates deviceID="AA:BB:CC:DD:EE:FF">
              <volumeUpdated>
                <volume>
                  <targetvolume>42</targetvolume>
                  <actualvolume>42</actualvolume>
                  <muteenabled>false</muteenabled>
                </volume>
              </volumeUpdated>
            </updates>
            """;

        var result = RoundTrip<SpeakerUpdates>(xml);

        Assert.Equal("AA:BB:CC:DD:EE:FF", result.DeviceID);
        Assert.NotNull(result.VolumeUpdated);
        Assert.NotNull(result.VolumeUpdated!.Volume);
        Assert.Equal(42, result.VolumeUpdated.Volume!.TargetVolume);
        Assert.Equal(42, result.VolumeUpdated.Volume.ActualVolume);
        Assert.False(result.VolumeUpdated.Volume.MuteEnabled);
    }

    [Fact]
    public void SpeakerUpdates_NowPlayingUpdated_ShouldDeserialize()
    {
        const string xml = """
            <updates deviceID="AA:BB:CC:DD:EE:FF">
              <nowPlayingUpdated>
                <nowPlaying deviceID="AA:BB:CC:DD:EE:FF" source="INTERNET_RADIO">
                  <track>Some Track</track>
                  <artist>Some Artist</artist>
                  <album>Some Album</album>
                  <stationName>My Station</stationName>
                  <playStatus>PLAY_STATE</playStatus>
                </nowPlaying>
              </nowPlayingUpdated>
            </updates>
            """;

        var result = RoundTrip<SpeakerUpdates>(xml);

        Assert.NotNull(result.NowPlayingUpdated);
        Assert.NotNull(result.NowPlayingUpdated!.NowPlaying);
        Assert.Equal("Some Track", result.NowPlayingUpdated.NowPlaying!.Track);
        Assert.Equal("Some Artist", result.NowPlayingUpdated.NowPlaying.Artist);
        Assert.Equal("INTERNET_RADIO", result.NowPlayingUpdated.NowPlaying.Source);
    }

    [Fact]
    public void SpeakerUpdates_BassUpdated_ShouldDeserialize()
    {
        const string xml = """
            <updates deviceID="AA:BB:CC:DD:EE:FF">
              <bassUpdated>
                <bass>
                  <targetbass>-3</targetbass>
                  <actualbass>-3</actualbass>
                </bass>
              </bassUpdated>
            </updates>
            """;

        var result = RoundTrip<SpeakerUpdates>(xml);

        Assert.NotNull(result.BassUpdated);
        Assert.NotNull(result.BassUpdated!.Bass);
        Assert.Equal(-3, result.BassUpdated.Bass!.ActualBass);
        Assert.Equal(-3, result.BassUpdated.Bass.TargetBass);
    }

    [Fact]
    public void SpeakerUpdates_VolumeUpdated_WithMute_ShouldDeserialize()
    {
        const string xml = """
            <updates deviceID="AA:BB:CC:DD:EE:FF">
              <volumeUpdated>
                <volume>
                  <targetvolume>30</targetvolume>
                  <actualvolume>30</actualvolume>
                  <muteenabled>true</muteenabled>
                </volume>
              </volumeUpdated>
            </updates>
            """;

        var result = RoundTrip<SpeakerUpdates>(xml);

        Assert.NotNull(result.VolumeUpdated?.Volume);
        Assert.True(result.VolumeUpdated!.Volume!.MuteEnabled);
        Assert.Equal(30, result.VolumeUpdated.Volume.ActualVolume);
    }

    [Fact]
    public void SpeakerUpdates_RecentsUpdated_ShouldDeserialize()
    {
        const string xml = """
            <updates deviceID="AA:BB:CC:DD:EE:FF">
              <recentsUpdated>
                <recents>
                  <recent deviceID="AA:BB:CC:DD:EE:FF" utcTime="1716914200" id="recent-1">
                    <contentItem source="INTERNET_RADIO" type="stationurl" location="http://stream.example" sourceAccount="" isPresetable="true">
                      <itemName>Jazz FM</itemName>
                    </contentItem>
                  </recent>
                </recents>
              </recentsUpdated>
            </updates>
            """;

        var result = RoundTrip<SpeakerUpdates>(xml);

        Assert.NotNull(result.RecentsUpdated?.Recents);
        Assert.Single(result.RecentsUpdated!.Recents!.Items);
        Assert.Equal("Jazz FM", result.RecentsUpdated.Recents.Items[0].ContentItem?.ItemName);
    }

    [Fact]
    public void SpeakerUpdates_ConnectionStateUpdated_ShouldDeserialize()
    {
        const string xml = """
            <updates deviceID="AA:BB:CC:DD:EE:FF">
              <connectionStateUpdated>
                <connectionState state="CONNECTED" signal="STRONG" />
              </connectionStateUpdated>
            </updates>
            """;

        var result = RoundTrip<SpeakerUpdates>(xml);

        Assert.Equal("CONNECTED", result.ConnectionStateUpdated?.ConnectionState?.State);
        Assert.Equal("STRONG", result.ConnectionStateUpdated?.ConnectionState?.Signal);
    }
}
