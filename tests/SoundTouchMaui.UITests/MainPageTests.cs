namespace SoundTouchMaui.UITests;

[Collection("UI Tests")]
[Trait("Category", "UI")]
public sealed class MainPageTests(EmulatorFixture emulator, AppFixture app) : IAsyncLifetime
{
    private readonly EmulatorFixture _emulator = emulator;
    private readonly AppFixture _app = app;

    public async Task InitializeAsync()
    {
        // Each MainPage test starts from a known emulator state (STANDBY, volume=1) — keeps the
        // suite order-independent and avoids accidental loud playback against a real speaker.
        await _emulator.ResetSpeakerStateAsync();

        // Tests that navigate to Browse or About leave the app on a different page; relaunch so
        // every test starts on MainPage. resetState=false preserves the saved host/port so the
        // app auto-connects to the emulator on launch instead of going back through Setup.
        if (!UiTestHelpers.HasElement(_app.Driver, "MainPage"))
        {
            await _app.RestartAsync(resetState: false);
        }

        if (!UiTestHelpers.HasElement(_app.Driver, "MainPage"))
        {
            // Fall back to the manual-connect flow only if the auto-connect didn't land us on Main
            // (e.g. very first run after a full reset).
            await UiTestActions.ConnectToEmulatorAsync(_app.Driver, _emulator.HttpPort);
        }

        await UiTestHelpers.WaitForPageAsync(_app.Driver, "MainPage", TimeSpan.FromSeconds(30));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    [TestPriority(10)]
    public async Task Page_shows_speaker_name_from_emulator()
    {
        await UiTestHelpers.WaitForPageAsync(_app.Driver, "MainPage", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(
            _app.Driver,
            "Emulator Speaker",
            TimeSpan.FromSeconds(30)
        );
    }

    [Fact]
    [TestPriority(11)]
    public async Task Volume_up_and_down_buttons_work()
    {
        var before = await GetActualVolumeAsync();

        await UiTestHelpers.ClickAsync(_app.Driver, "MainVolumeUpButton");
        await UiTestHelpers.WaitUntilAsync(
            async () => await GetActualVolumeAsync() > before,
            "Volume up did not increase the emulator volume."
        );

        var afterUp = await GetActualVolumeAsync();

        await UiTestHelpers.ClickAsync(_app.Driver, "MainVolumeDownButton");
        await UiTestHelpers.WaitUntilAsync(
            async () => await GetActualVolumeAsync() < afterUp,
            "Volume down did not decrease the emulator volume."
        );
    }

    [Fact]
    [TestPriority(12)]
    public async Task Play_pause_button_toggles_play_status()
    {
        await EnsureActivePlaybackAsync();
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "MainBusyIndicator");

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPlayPauseButton");
        await UiTestHelpers.WaitUntilAsync(
            async () => await GetPlayStatusAsync() == "PAUSE_STATE",
            "Play/pause did not pause playback.",
            TimeSpan.FromSeconds(30)
        );
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "PAUSE_STATE", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "MainBusyIndicator");

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPlayPauseButton");
        await UiTestHelpers.WaitUntilAsync(
            async () => await GetPlayStatusAsync() == "PLAY_STATE",
            "Play/pause did not resume playback.",
            TimeSpan.FromSeconds(30)
        );
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "PLAY_STATE", TimeSpan.FromSeconds(30));
    }

    [Fact]
    [TestPriority(13)]
    public async Task Power_button_toggles_standby()
    {
        await EnsureActivePlaybackAsync();
        await UiTestHelpers.WaitForElementAsync(_app.Driver, "MainPowerStateLabel");
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "MainBusyIndicator");

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPowerButton");
        await UiTestHelpers.WaitUntilAsync(
            async () => await IsStandbyAsync(),
            "Power button did not place the emulator into standby.",
            TimeSpan.FromSeconds(30)
        );
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "STANDBY", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "MainBusyIndicator");

        await UiTestHelpers.ClickAsync(_app.Driver, "MainPowerButton");
        await UiTestHelpers.WaitUntilAsync(
            async () => !await IsStandbyAsync(),
            "Power button did not wake the emulator.",
            TimeSpan.FromSeconds(30)
        );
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

    [Fact]
    [TestPriority(15)]
    public async Task Tapping_preset_starts_playback_and_highlights_slot()
    {
        await UiTestHelpers.WaitForElementAsync(_app.Driver, "MainPresetsList");
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "MainBusyIndicator");

        var preset = UiTestHelpers.FindElementsByText(_app.Driver, "Radio 538").FirstOrDefault();
        Assert.NotNull(preset);
        preset!.Click();

        await UiTestHelpers.WaitUntilAsync(
            async () => await GetPlayStatusAsync() == "PLAY_STATE",
            "Tapping a preset did not start playback on the emulator.",
            TimeSpan.FromSeconds(30)
        );

        await UiTestHelpers.WaitUntilAsync(
            async () => !await IsStandbyAsync(),
            "Tapping a preset did not wake the emulator from STANDBY.",
            TimeSpan.FromSeconds(30)
        );

        // App-side: the now-playing card should show the preset name and PLAY_STATE.
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "Radio 538", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "PLAY_STATE", TimeSpan.FromSeconds(30));
    }

    [Fact]
    [TestPriority(16)]
    public async Task Refresh_toolbar_reloads_state_from_emulator()
    {
        // Mutate state out-of-band via the emulator API, then ensure tapping refresh pulls it into the UI.
        await _emulator.SetVolumeAsync(42);
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "MainBusyIndicator");

        await UiTestHelpers.ClickAsync(_app.Driver, "MainRefreshToolbarItem");

        await UiTestHelpers.WaitUntilAsync(
            async () =>
            {
                var actual = await GetActualVolumeAsync();
                return actual == 42;
            },
            "Refreshing did not pick up the out-of-band volume change.",
            TimeSpan.FromSeconds(30)
        );

        await UiTestHelpers.WaitForTextAsync(_app.Driver, "42", TimeSpan.FromSeconds(30));
    }

    [Fact]
    [TestPriority(17)]
    public async Task Live_status_indicator_reports_connection()
    {
        var live = await UiTestHelpers.WaitForElementAsync(
            _app.Driver,
            "MainLiveStatusLabel",
            TimeSpan.FromSeconds(30)
        );

        // The label cycles through "Connecting…" → "Live" once the WebSocket handshake completes.
        // Give it a moment to settle, then assert it isn't stuck on an error string.
        await UiTestHelpers.WaitUntilAsync(
            () =>
            {
                var current = UiTestHelpers.ReadElementText(live) ?? string.Empty;
                return Task.FromResult(!string.IsNullOrWhiteSpace(current));
            },
            "Live status label never produced a value.",
            TimeSpan.FromSeconds(30)
        );

        var text = UiTestHelpers.ReadElementText(live) ?? string.Empty;
        Assert.DoesNotContain("error", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [TestPriority(18)]
    public async Task About_toolbar_navigates_to_about_page()
    {
        await UiTestHelpers.ClickAsync(_app.Driver, "MainAboutToolbarItem");
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "AfterTouch", TimeSpan.FromSeconds(30));
        // "Appearance" is the Label above the theme picker — reliably visible on Mac Catalyst.
        // The Picker title "Theme" is not accessible when an item is already selected.
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "Appearance", TimeSpan.FromSeconds(30));
    }

    [Fact]
    [TestPriority(19)]
    public async Task Browse_toolbar_navigates_to_browse_page()
    {
        await UiTestHelpers.ClickAsync(_app.Driver, "MainBrowseToolbarItem");
        await UiTestHelpers.WaitForPageAsync(_app.Driver, "BrowsePage", TimeSpan.FromSeconds(30));
    }

    private async Task EnsureActivePlaybackAsync()
    {
        if (!await IsStandbyAsync())
        {
            return;
        }

        // Guard: if a previous test's SafeAsync is still running (IsBusy=true), the preset click
        // would be silently dropped. Wait for the busy indicator to clear first.
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "MainBusyIndicator");

        var preset = UiTestHelpers.FindElementsByText(_app.Driver, "Radio 538").FirstOrDefault();
        Assert.NotNull(preset);
        preset!.Click();

        await UiTestHelpers.WaitUntilAsync(
            async () => !await IsStandbyAsync(),
            "Selecting a preset did not wake the emulator.",
            TimeSpan.FromSeconds(30)
        );
        await UiTestHelpers.WaitUntilAsync(
            async () => await GetPlayStatusAsync() == "PLAY_STATE",
            "Selecting a preset did not start playback.",
            TimeSpan.FromSeconds(30)
        );
    }

    private async Task<int> GetActualVolumeAsync()
    {
        var document = await _emulator.GetVolumeDocumentAsync();
        return int.Parse(document.Root!.Element("actualvolume")!.Value);
    }

    private async Task<bool> IsStandbyAsync()
    {
        var nowPlaying = await _emulator.GetNowPlayingDocumentAsync();
        return string.Equals(
            nowPlaying.Root?.Attribute("source")?.Value,
            "STANDBY",
            StringComparison.OrdinalIgnoreCase
        );
    }

    private async Task<string?> GetPlayStatusAsync()
    {
        var nowPlaying = await _emulator.GetNowPlayingDocumentAsync();
        return nowPlaying.Root?.Element("playStatus")?.Value;
    }
}
