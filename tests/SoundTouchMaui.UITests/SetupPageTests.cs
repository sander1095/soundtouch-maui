using OpenQA.Selenium;

namespace SoundTouchMaui.UITests;

[Collection("UI Tests")]
[Trait("Category", "UI")]
public sealed class SetupPageTests(EmulatorFixture emulator, AppFixture app) : IAsyncLifetime
{
    private readonly EmulatorFixture _emulator = emulator;
    private readonly AppFixture _app = app;

    public Task InitializeAsync() => _app.RestartAsync(resetState: true);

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
        await EnsureManualConnectVisibleAsync();
        Assert.True(UiTestHelpers.HasElement(_app.Driver, "SetupHostEntry"));

        await UiTestHelpers.ClickAsync(_app.Driver, "SetupManualToggleButton");
        await UiTestHelpers.WaitForMissingElementAsync(_app.Driver, "SetupHostEntry");

        await UiTestHelpers.ClickAsync(_app.Driver, "SetupManualToggleButton");
        await UiTestHelpers.WaitForElementAsync(_app.Driver, "SetupHostEntry");
    }

    [Fact]
    [TestPriority(3)]
    public async Task Invalid_connection_shows_error()
    {
        await EnsureManualConnectVisibleAsync();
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
        await EnsureManualConnectVisibleAsync();
        await UiTestHelpers.EnterTextAsync(_app.Driver, "SetupHostEntry", "127.0.0.1");
        await UiTestHelpers.EnterTextAsync(_app.Driver, "SetupPortEntry", _emulator.HttpPort.ToString());

        await UiTestHelpers.ClickAsync(_app.Driver, "SetupConnectButton");

        await UiTestHelpers.WaitForPageAsync(_app.Driver, "MainPage", TimeSpan.FromSeconds(30));
        await UiTestHelpers.WaitForTextAsync(_app.Driver, "Emulator Speaker", TimeSpan.FromSeconds(30));
    }

    private async Task EnsureManualConnectVisibleAsync()
    {
        await UiTestHelpers.WaitForPageAsync(_app.Driver, "SetupPage", TimeSpan.FromSeconds(30));
        if (!UiTestHelpers.HasElement(_app.Driver, "SetupHostEntry"))
        {
            await UiTestHelpers.ClickAsync(_app.Driver, "SetupManualToggleButton");
            await UiTestHelpers.WaitForElementAsync(_app.Driver, "SetupHostEntry");
        }
    }
}
