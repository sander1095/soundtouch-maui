using System.Diagnostics;
using System.Net.Http;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Mac;

namespace SoundTouchMaui.UITests;

public sealed class AppFixture : IAsyncLifetime
{
    private static readonly HttpClient HttpClient = new();
    private Process? _appiumProcess;
    private bool _ownsAppiumProcess;

    public MacDriver Driver { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await EnsureAppiumStartedAsync();
        await RestartAsync(resetState: true);
    }

    public async Task RestartAsync(bool resetState)
    {
        await EmulatorFixture.EnsureStartedAsync();
        await EnsureAppiumStartedAsync();

        DisposeDriver();

        if (resetState)
        {
            ResetAppState();
        }

        var appPath = FindAppBundle();
        var options = new AppiumOptions
        {
            PlatformName = "mac",
            AutomationName = "mac2"
        };

        options.AddAdditionalAppiumOption("appPath", appPath);
        options.AddAdditionalAppiumOption("newCommandTimeout", 120);

        Driver = new MacDriver(new Uri($"http://127.0.0.1:{UiTestEnvironment.AppiumPort}"), options);
        Driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromMilliseconds(250);

        await Task.Delay(2_000);
    }

    public Task DisposeAsync()
    {
        DisposeDriver();

        if (_ownsAppiumProcess && _appiumProcess is { HasExited: false })
        {
            _appiumProcess.Kill(entireProcessTree: true);
            _appiumProcess.WaitForExit(5_000);
        }

        _appiumProcess?.Dispose();
        _appiumProcess = null;
        _ownsAppiumProcess = false;

        return Task.CompletedTask;
    }

    private async Task EnsureAppiumStartedAsync()
    {
        if (await IsAppiumReadyAsync())
        {
            return;
        }

        if (_appiumProcess is { HasExited: false })
        {
            return;
        }

        _appiumProcess?.Dispose();
        _appiumProcess = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "appium",
                Arguments = $"--address 127.0.0.1 --port {UiTestEnvironment.AppiumPort}",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        try
        {
            if (!_appiumProcess.Start())
            {
                throw new InvalidOperationException("Failed to start the Appium server process.");
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "Failed to start Appium. Install it with `npm install -g appium` and `appium driver install mac2`.",
                ex);
        }

        _ownsAppiumProcess = true;
        _ = _appiumProcess.StandardOutput.ReadLineAsync();
        _ = _appiumProcess.StandardError.ReadLineAsync();

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (await IsAppiumReadyAsync())
            {
                return;
            }

            if (_appiumProcess is { HasExited: true } exited)
            {
                var error = await exited.StandardError.ReadToEndAsync();
                throw new InvalidOperationException($"Appium exited before becoming ready. {error}".Trim());
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("Appium did not start within 30 seconds.");
    }

    private static async Task<bool> IsAppiumReadyAsync()
    {
        try
        {
            using var response = await HttpClient.GetAsync($"http://127.0.0.1:{UiTestEnvironment.AppiumPort}/status");
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private void DisposeDriver()
    {
        if (Driver is null)
        {
            return;
        }

        try
        {
            Driver.Quit();
        }
        catch
        {
            // Ignore cleanup errors while tearing down a failed session.
        }
        finally
        {
            Driver.Dispose();
            Driver = null!;
        }
    }

    private static void ResetAppState()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = new[]
        {
            Path.Combine(home, "Library", "Containers", UiTestEnvironment.BundleId),
            Path.Combine(home, "Library", "Preferences", $"{UiTestEnvironment.BundleId}.plist"),
            Path.Combine(home, "Library", "Application Support", UiTestEnvironment.BundleId),
            Path.Combine(home, "Library", "Caches", UiTestEnvironment.BundleId)
        };

        foreach (var path in candidates)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static string FindAppBundle()
    {
        var appPath = UiTestEnvironment.AppBundlePath;
        if (!Directory.Exists(appPath))
        {
            throw new FileNotFoundException(
                $"App bundle not found at {appPath}. Build it with: dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst /p:_RequireCodeSigning=false",
                appPath);
        }

        return appPath;
    }
}
