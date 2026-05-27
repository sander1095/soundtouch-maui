using System.Text.Json;
using SoundTouchMaui.Models;

namespace SoundTouchMaui.Tests;

public class BmxNavResponseJsonTests
{
    [Fact]
    public void Deserialize_ShouldHandleHappyPath()
    {
        const string json = """
            {
              "_links": {
                "self": { "href": "/bmx/tunein/v1/navigate/root" }
              },
              "bmx_sections": [
                {
                  "name": "Local Radio",
                  "items": [
                    {
                      "name": "BBC Radio 6",
                      "subtitle": "UK",
                      "type": "station",
                      "_links": {
                        "bmx_playback": { "href": "/bmx/tunein/v1/play/123", "type": "audio/mp3" }
                      }
                    }
                  ]
                }
              ]
            }
            """;

        var response = JsonSerializer.Deserialize<BmxNavResponse>(json);

        Assert.NotNull(response);
        Assert.NotNull(response.Sections);
        Assert.Single(response.Sections);
        Assert.Single(response.Sections[0].Items!);
        Assert.Equal("BBC Radio 6", response.Sections[0].Items![0].Name);
        Assert.True(response.Sections[0].Items![0].IsPlayable);
    }

    [Fact]
    public void Deserialize_ShouldAllowNullSections()
    {
        const string json = """
            {
              "_links": {
                "self": { "href": "/bmx/tunein/v1/navigate/root" }
              },
              "bmx_sections": null
            }
            """;

        var response = JsonSerializer.Deserialize<BmxNavResponse>(json);

        Assert.NotNull(response);
        Assert.Null(response.Sections);
    }

    [Fact]
    public void Deserialize_ShouldAllowSectionWithNullItems_BerlinCase()
    {
        const string json = """
            {
              "bmx_sections": [
                {
                  "name": "Berlin",
                  "items": null,
                  "_links": {
                    "self": { "href": "/bmx/tunein/v1/navigate/berlin" }
                  }
                }
              ]
            }
            """;

        var response = JsonSerializer.Deserialize<BmxNavResponse>(json);

        Assert.NotNull(response);
        Assert.NotNull(response.Sections);
        Assert.Single(response.Sections);
        Assert.Equal("Berlin", response.Sections[0].Name);
        Assert.Null(response.Sections[0].Items);
    }
}
