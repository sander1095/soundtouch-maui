using OpenQA.Selenium;

namespace SoundTouchMaui.UITests;

/// <summary>
/// Higher-level test actions shared between page test classes. Each method assumes the app is already
/// running and brings the UI to the named state, regardless of where it starts from.
/// </summary>
internal static class UiTestActions
{
    public static async Task EnsureManualConnectVisibleAsync(IWebDriver driver)
    {
        await UiTestHelpers.WaitForPageAsync(driver, "SetupPage", TimeSpan.FromSeconds(30));

        // On Mac Catalyst hidden views can linger in the accessibility tree, so we check
        // element.Displayed to confirm the section is actually on-screen, not merely accessible.
        if (UiTestHelpers.IsDisplayed(driver, "SetupHostEntry"))
        {
            return;
        }

        await UiTestHelpers.ClickAsync(driver, "SetupManualToggleButton");
        await UiTestHelpers.WaitForElementDisplayedAsync(driver, "SetupHostEntry");
    }

    public static async Task ConnectToEmulatorAsync(IWebDriver driver, int httpPort)
    {
        if (UiTestHelpers.HasElement(driver, "MainPage"))
        {
            return;
        }

        await EnsureManualConnectVisibleAsync(driver);
        await UiTestHelpers.EnterTextAsync(
            driver,
            "SetupHostEntry",
            UiTestEnvironment.AppFacingHost
        );
        await UiTestHelpers.EnterTextAsync(driver, "SetupPortEntry", httpPort.ToString());
        await UiTestHelpers.ClickAsync(driver, "SetupConnectButton");
        await UiTestHelpers.WaitForPageAsync(driver, "MainPage", TimeSpan.FromSeconds(30));
    }
}
