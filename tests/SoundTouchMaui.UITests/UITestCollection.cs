using System.Text;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: CollectionBehavior(DisableTestParallelization = true, MaxParallelThreads = 1)]
[assembly: TestCaseOrderer("SoundTouchMaui.UITests.PriorityOrderer", "SoundTouchMaui.UITests")]

namespace SoundTouchMaui.UITests;

[CollectionDefinition("UI Tests", DisableParallelization = true)]
public sealed class UITestCollection
    : ICollectionFixture<EmulatorFixture>,
        ICollectionFixture<AppFixture> { }

[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestPriorityAttribute(int priority) : Attribute
{
    public int Priority { get; } = priority;
}

internal sealed class PriorityOrderer : ITestCaseOrderer
{
    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases)
        where TTestCase : ITestCase
    {
        var sorted = new SortedDictionary<int, List<TTestCase>>();

        foreach (var testCase in testCases)
        {
            var priority = 0;
            foreach (
                var attribute in testCase.TestMethod.Method.GetCustomAttributes(
                    typeof(TestPriorityAttribute).AssemblyQualifiedName!
                )
            )
            {
                priority = attribute.GetNamedArgument<int>(nameof(TestPriorityAttribute.Priority));
            }

            if (!sorted.TryGetValue(priority, out var bucket))
            {
                bucket = [];
                sorted.Add(priority, bucket);
            }

            bucket.Add(testCase);
        }

        foreach (var bucket in sorted.OrderBy(pair => pair.Key))
        {
            foreach (
                var testCase in bucket.Value.OrderBy(testCase => testCase.TestMethod.Method.Name)
            )
            {
                yield return testCase;
            }
        }
    }
}

internal static class UiTestHelpers
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    public static async Task<IWebElement> WaitForElementAsync(
        IWebDriver driver,
        string automationId,
        TimeSpan? timeout = null
    )
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (DateTime.UtcNow < deadline)
        {
            var matches = driver.FindElements(MobileBy.AccessibilityId(automationId));
            if (matches.Count > 0)
            {
                return matches[0];
            }

            await Task.Delay(250);
        }

        throw new TimeoutException($"Timed out waiting for accessibility id '{automationId}'.");
    }

    public static async Task WaitForMissingElementAsync(
        IWebDriver driver,
        string automationId,
        TimeSpan? timeout = null
    )
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (DateTime.UtcNow < deadline)
        {
            if (driver.FindElements(MobileBy.AccessibilityId(automationId)).Count == 0)
            {
                return;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException(
            $"Timed out waiting for accessibility id '{automationId}' to disappear."
        );
    }

    public static bool HasElement(IWebDriver driver, string automationId) =>
        driver.FindElements(MobileBy.AccessibilityId(automationId)).Count > 0;

    public static async Task ClickAsync(IWebDriver driver, string automationId)
    {
        var element = await WaitForElementAsync(driver, automationId);
        element.Click();
    }

    public static async Task EnterTextAsync(IWebDriver driver, string automationId, string value)
    {
        var element = await WaitForElementAsync(driver, automationId);
        element.Click();

        switch (UiTestEnvironment.Platform)
        {
            case UiTestPlatform.Mac:
                // mac2 driver Clear() is unreliable on Entry controls — select-all then
                // type-over replaces the existing value deterministically.
                try
                {
                    element.SendKeys(Keys.Command + "a" + Keys.Command);
                    element.SendKeys(Keys.Delete);
                }
                catch
                {
                    try
                    {
                        element.Clear();
                    }
                    catch
                    { /* swallowed — mac2 sometimes throws here too */
                    }
                }
                break;

            case UiTestPlatform.Windows:
                try
                {
                    element.SendKeys(Keys.Control + "a" + Keys.Control);
                    element.SendKeys(Keys.Delete);
                }
                catch
                {
                    try
                    {
                        element.Clear();
                    }
                    catch
                    { /* best-effort */
                    }
                }
                break;

            default: // Android and any future platforms
                try
                {
                    element.Clear();
                }
                catch
                { /* best-effort */
                }
                break;
        }

        element.SendKeys(value);
    }

    public static async Task WaitForPageAsync(
        IWebDriver driver,
        string automationId,
        TimeSpan? timeout = null
    ) => _ = await WaitForElementAsync(driver, automationId, timeout);

    public static async Task WaitForTextAsync(
        IWebDriver driver,
        string text,
        TimeSpan? timeout = null
    )
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (DateTime.UtcNow < deadline)
        {
            if (FindElementsByText(driver, text).Count > 0)
            {
                return;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException($"Timed out waiting for text '{text}'.");
    }

    public static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        string failureMessage,
        TimeSpan? timeout = null
    )
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException(failureMessage);
    }

    public static string? GetElementText(IWebDriver driver, string automationId)
    {
        var elements = driver.FindElements(MobileBy.AccessibilityId(automationId));
        return elements.Count > 0 ? ReadElementText(elements[0]) : null;
    }

    /// <summary>
    /// Returns true if the element exists in the accessibility tree AND is actually displayed
    /// (not merely accessible-but-hidden). On Mac Catalyst, <c>IsVisible=false</c> views can
    /// remain in the accessibility tree while their native <c>isHidden</c> flag is set — use
    /// <see cref="IWebElement.Displayed"/> to distinguish the two states.
    /// </summary>
    public static bool IsDisplayed(IWebDriver driver, string automationId)
    {
        var elements = driver.FindElements(MobileBy.AccessibilityId(automationId));
        if (elements.Count == 0)
            return false;
        try
        {
            return elements[0].Displayed;
        }
        catch
        {
            return false;
        }
    }

    public static async Task WaitForElementDisplayedAsync(
        IWebDriver driver,
        string automationId,
        TimeSpan? timeout = null
    ) =>
        await WaitUntilAsync(
            () => Task.FromResult(IsDisplayed(driver, automationId)),
            $"Timed out waiting for '{automationId}' to be displayed.",
            timeout
        );

    public static async Task WaitForElementNotDisplayedAsync(
        IWebDriver driver,
        string automationId,
        TimeSpan? timeout = null
    ) =>
        await WaitUntilAsync(
            () => Task.FromResult(!IsDisplayed(driver, automationId)),
            $"Timed out waiting for '{automationId}' to stop being displayed.",
            timeout
        );

    public static IReadOnlyCollection<IWebElement> FindElementsByText(
        IWebDriver driver,
        string text
    )
    {
        var literal = ToXPathLiteral(text);

        // Each platform exposes text in different XML attributes inside the accessibility tree.
        var xpath = UiTestEnvironment.Platform switch
        {
            UiTestPlatform.Android =>
                $"//*[contains(@content-desc, {literal}) or contains(@text, {literal})]",
            UiTestPlatform.Windows =>
                $"//*[contains(@Name, {literal}) or contains(@AutomationId, {literal})]",
            _ =>
            // Mac Catalyst (mac2 driver)
            $"//*[contains(@label, {literal}) or contains(@value, {literal}) or contains(@name, {literal}) or contains(., {literal})]",
        };

        return driver.FindElements(By.XPath(xpath));
    }

    public static string? ReadElementText(IWebElement element)
    {
        // Each platform exposes element text via different attributes.
        IEnumerable<string?> candidates = UiTestEnvironment.Platform switch
        {
            UiTestPlatform.Android =>
            [
                element.Text,
                SafeGetAttribute(element, "content-desc"),
                SafeGetAttribute(element, "resource-id"),
            ],
            UiTestPlatform.Windows =>
            [
                element.Text,
                SafeGetAttribute(element, "Name"),
                SafeGetAttribute(element, "AutomationId"),
            ],
            _ =>
            [
                // Mac Catalyst (mac2 driver)
                element.Text,
                SafeGetAttribute(element, "label"),
                SafeGetAttribute(element, "value"),
                SafeGetAttribute(element, "name"),
                SafeGetAttribute(element, "AXValue"),
            ],
        };

        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static async Task CaptureFailureArtifactsAsync(IWebDriver? driver, string testName)
    {
        if (driver is null)
        {
            return;
        }

        try
        {
            var directory = Path.Combine(AppContext.BaseDirectory, "artifacts");
            Directory.CreateDirectory(directory);

            var safeName = string.Concat(
                testName.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_')
            );
            var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            var basePath = Path.Combine(directory, $"{safeName}_{timestamp}");

            if (driver is ITakesScreenshot screenshotTaker)
            {
                try
                {
                    var screenshot = screenshotTaker.GetScreenshot();
                    screenshot.SaveAsFile($"{basePath}.png");
                }
                catch
                {
                    // Best-effort — the driver may be in an unhealthy state.
                }
            }

            try
            {
                await File.WriteAllTextAsync(
                    $"{basePath}.xml",
                    driver.PageSource ?? string.Empty,
                    Encoding.UTF8
                );
            }
            catch
            {
                // Best-effort — page source isn't always available after a failed session.
            }
        }
        catch
        {
            // Artifact capture must never mask the original test failure.
        }
    }

    private static string? SafeGetAttribute(IWebElement element, string attribute)
    {
        try
        {
            return element.GetAttribute(attribute);
        }
        catch
        {
            return null;
        }
    }

    private static string ToXPathLiteral(string value)
    {
        if (!value.Contains('\''))
        {
            return $"'{value}'";
        }

        if (!value.Contains('"'))
        {
            return $"\"{value}\"";
        }

        var parts = value.Split('\'');
        return $"concat('{string.Join("', \"'\", '", parts)}')";
    }
}
