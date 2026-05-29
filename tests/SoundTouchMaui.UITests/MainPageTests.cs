using System.Xml.Linq;
using OpenQA.Selenium;

namespace SoundTouchMaui.UITests;

[Collection("UI Tests")]
[Trait("Category", "UI")]
public sealed class MainPageTests(EmulatorFixture emulator, AppFixture app) : IAsyncLifetime
{
    private readonly EmulatorFixture _emulator = emulator;
    private readonly AppFixture _app = app;

    public async Task InitializeAsync()
    {
        if (!UiTestHelpers.HasElement(_app.Driver, "MainPage"))
        {
            await ConnectToEmulatorAsync();
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    [TestPriority(10)]
    public async Task Page_shows_speaker_name_from_emulator()
    {
        await UiTestHelpers.WaitForPageAsync(_app.Driver, "MainPage", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "Emulator Speaker", TimeSpan.FromSeconds(30));
    }

    [Fact]
    [TestPriority(11)]
    public async Task Volume_up_and_down_buttons_work()
    {
        var before = await GetActualVolumeAsync();

        await UiTestHelpers.ClickAsync(_app.Driver, "MainVolumeUpButton");
        await UiTestHelpers.WaitUntilAsync(async () => await GetActualVolumeAsync() == Math.Min(100, before + 1), "Volume up did not change the emulator volume.");

        await UiTestHelpers.ClickAsync(_app.Driver, "MainVolumeDownButton");
        await UiTestHelpers.WaitUntilAsync(async () => await GetActualVolumeAsync() == before, "Volume down did not restore the emulator volume.");
    }

    [Fact]
    [TestPriority(12)]
    public async Task Play_pause_button_changes_state()
    {
        await EnsureActivePlaybackAsync();

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPlayPauseButton");
        await UiTestHelpers.WaitUntilAsync(async () => await GetPlayStatusAsync() == "PAUSE_STATE", "Play/pause did not pause playback.", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "PAUSE_STATE", TimeSpan.FromSeconds(30));

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPlayPauseButton");
        await UiTestHelpers.WaitUntilAsync(async () => await GetPlayStatusAsync() == "PLAY_STATE", "Play/pause did not resume playback.", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "PLAY_STATE", TimeSpan.FromSeconds(30));
    }

    [Fact]
    [TestPriority(13)]
    public async Task Power_button_toggles_standby()
    {
        await EnsureActivePlaybackAsync();
        await UiTestHelpers.WaitForElementAsync(_app.Driver, "MainPowerStateLabel");

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPowerButton");
        await UiTestHelpers.WaitUntilAsync(async () => await IsStandbyAsync(), "Power button did not place the emulator into standby.", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "STANDBY", TimeSpan.FromSeconds(30));

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPowerButton");
        await UiTestHelpers.WaitUntilAsync(async () => !await IsStandbyAsync(), "Power button did not wake the emulator.", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "READY", TimeSpan.FromSeconds(30));
    }

    [Fact]
    [TestPriority(14)]
    public async Task Presets_are_displayed()
    {
        await UiTestHelpers.WaitForElementAsync(_app.Driver, "MainPresetsList");
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "Radio 538", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "BBC Radio 1", TimeSpan.FromSeconds(30));
    }

    private async Task ConnectToEmulatorAsync()
    {
        if (UiTestHelpers.HasElement(_app.Driver, "MainPage"))
        {
            return;
        }

        await UiTestHelpers.WaitForPageAsync(_app.Driver, "SetupPage", TimeSpan.FromSeconds(30));
        if (!UiTestHelpers.HasElement(_app.Driver, "SetupHostEntry"))
        {
            await UiTestHelpers.ClickAsync(_app.Driver, "SetupManualToggleButton");
            await UiTestHelpers.WaitForElementAsync(_app.Driver, "SetupHostEntry");
        }

        await UiTestHelpers.EnterTextAsync(_app.Driver, "SetupHostEntry", "127.0.0.1");
        await UiTestHelpers.EnterTextAsync(_app.Driver, "SetupPortEntry", _emulator.HttpPort.ToString());
        await UiTestHelpers.ClickAsync(_app.Driver, "SetupConnectButton");
        await UiTestHelpers.WaitForPageAsync(_app.Driver, "MainPage", TimeSpan.FromSeconds(30));
    }

    private async Task EnsureActivePlaybackAsync()
    {
        await ConnectToEmulatorAsync();
        if (!await IsStandbyAsync())
        {
            return;
        }

        var preset = UiTestHelpers.FindElementsByText(_app.Driver, "Radio 538").FirstOrDefault();
        Assert.NotNull(preset);
        preset!.Click();

        await UiTestHelpers.WaitUntilAsync(async () => !await IsStandbyAsync(), "Selecting a preset did not wake the emulator.", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitUntilAsync(async () => await GetPlayStatusAsync() == "PLAY_STATE", "Selecting a preset did not start playback.", TimeSpan.FromSeconds(30));
    }

    private async Task<int> GetActualVolumeAsync()
    {
        var document = await _emulator.GetVolumeDocumentAsync();
        return int.Parse(document.Root!.Element("actualvolume")!.Value);
    }

    private async Task<bool> IsStandbyAsync()
    {
        var nowPlaying = await _emulator.GetNowPlayingDocumentAsync();
        return string.Equals(nowPlaying.Root?.Attribute("source")?.Value, "STANDBY", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string?> GetPlayStatusAsync()
    {
        var nowPlaying = await _emulator.GetNowPlayingDocumentAsync();
        return nowPlaying.Root?.Element("playStatus")?.Value;
    }
}
