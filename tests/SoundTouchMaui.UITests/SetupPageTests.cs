namespace SoundTouchMaui.UITests;

[Collection("UI Tests")]
[Trait("Category", "UI")]
public sealed class SetupPageTests(EmulatorFixture emulator, AppFixture app) : IAsyncLifetime
{
    private readonly EmulatorFixture _emulator = emulator;
    private readonly AppFixture _app = app;

    public async Task InitializeAsync()
    {
        await _emulator.ResetSpeakerStateAsync();
        await _app.RestartAsync(resetState: true);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    [TestPriority(1)]
    public async Task App_starts_on_setup_page()
    {
        await UiTestHelpers.WaitForPageAsync(_app.Driver, "SetupPage", TimeSpan.FromSeconds(30));
        Assert.False(UiTestHelpers.HasElement(_app.Driver, "MainPage"));
    }

    [Fact]
    [TestPriority(2)]
    public async Task Manual_connect_section_can_be_toggled()
    {
        await UiTestActions.EnsureManualConnectVisibleAsync(_app.Driver);
        Assert.True(UiTestHelpers.IsDisplayed(_app.Driver, "SetupHostEntry"));

        await UiTestHelpers.ClickAsync(_app.Driver, "SetupManualToggleButton");
        // Use element.Displayed rather than accessibility-tree presence: on Mac Catalyst,
        // hidden views can linger in the tree while their native isHidden flag is set.
        await UiTestHelpers.WaitForElementNotDisplayedAsync(_app.Driver, "SetupHostEntry");

        await UiTestHelpers.ClickAsync(_app.Driver, "SetupManualToggleButton");
        await UiTestHelpers.WaitForElementDisplayedAsync(_app.Driver, "SetupHostEntry");
    }

    [Fact]
    [TestPriority(3)]
    public async Task Invalid_connection_shows_error()
    {
        await UiTestActions.EnsureManualConnectVisibleAsync(_app.Driver);
        await UiTestHelpers.EnterTextAsync(_app.Driver, "SetupHostEntry", "127.0.0.1");
        await UiTestHelpers.EnterTextAsync(_app.Driver, "SetupPortEntry", "1");

        await UiTestHelpers.ClickAsync(_app.Driver, "SetupConnectButton");
        await UiTestHelpers.WaitForElementAsync(_app.Driver, "SetupDismissStatusButton");
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "Failed to connect");

        await UiTestHelpers.ClickAsync(_app.Driver, "SetupDismissStatusButton");
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "SetupDismissStatusButton");
    }

    [Fact]
    [TestPriority(4)]
    public async Task Connecting_to_emulator_navigates_to_main_page()
    {
        await UiTestActions.ConnectToEmulatorAsync(_app.Driver, _emulator.HttpPort);
        await UiTestHelpers.WaitForTextAsync(
            _app.Driver,
            "Emulator Speaker",
            TimeSpan.FromSeconds(30)
        );
    }
}
