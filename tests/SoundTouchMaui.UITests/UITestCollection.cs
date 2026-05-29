using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: CollectionBehavior(DisableTestParallelization = true, MaxParallelThreads = 1)]
[assembly: TestCaseOrderer("SoundTouchMaui.UITests.PriorityOrderer", "SoundTouchMaui.UITests")]

namespace SoundTouchMaui.UITests;

[CollectionDefinition("UI Tests", DisableParallelization = true)]
public sealed class UITestCollection : ICollectionFixture<EmulatorFixture>, ICollectionFixture<AppFixture>
{
}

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
            foreach (var attribute in testCase.TestMethod.Method.GetCustomAttributes(typeof(TestPriorityAttribute).AssemblyQualifiedName!))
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
            foreach (var testCase in bucket.Value.OrderBy(testCase => testCase.TestMethod.Method.Name))
            {
                yield return testCase;
            }
        }
    }
}

internal static class UiTestHelpers
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    public static async Task<IWebElement> WaitForElementAsync(IWebDriver driver, string automationId, TimeSpan? timeout = null)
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

    public static async Task WaitForMissingElementAsync(IWebDriver driver, string automationId, TimeSpan? timeout = null)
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

        throw new TimeoutException($"Timed out waiting for accessibility id '{automationId}' to disappear.");
    }

    public static bool HasElement(IWebDriver driver, string automationId)
        => driver.FindElements(MobileBy.AccessibilityId(automationId)).Count > 0;

    public static async Task ClickAsync(IWebDriver driver, string automationId)
    {
        var element = await WaitForElementAsync(driver, automationId);
        element.Click();
    }

    public static async Task EnterTextAsync(IWebDriver driver, string automationId, string value)
    {
        var element = await WaitForElementAsync(driver, automationId);
        element.Click();
        try
        {
            element.Clear();
        }
        catch
        {
            // mac2 sometimes ignores Clear for text fields; sending new keys still works.
        }

        element.SendKeys(value);
    }

    public static async Task WaitForPageAsync(IWebDriver driver, string automationId, TimeSpan? timeout = null)
        => _ = await WaitForElementAsync(driver, automationId, timeout);

    public static async Task WaitForTextAsync(IWebDriver driver, string text, TimeSpan? timeout = null)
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

    public static async Task WaitUntilAsync(Func<Task<bool>> condition, string failureMessage, TimeSpan? timeout = null)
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

    public static IReadOnlyCollection<IWebElement> FindElementsByText(IWebDriver driver, string text)
    {
        var literal = ToXPathLiteral(text);
        return driver.FindElements(By.XPath($"//*[contains(@label, {literal}) or contains(@value, {literal}) or contains(@name, {literal}) or contains(., {literal})]"));
    }

    public static string? ReadElementText(IWebElement element)
    {
        foreach (var candidate in new[]
        {
            element.Text,
            SafeGetAttribute(element, "label"),
            SafeGetAttribute(element, "value"),
            SafeGetAttribute(element, "name"),
            SafeGetAttribute(element, "AXValue")
        })
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate;
            }
        }

        return null;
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
