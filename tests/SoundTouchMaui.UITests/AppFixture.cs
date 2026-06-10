using System.Diagnostics;
using System.Net.Http;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Android;
using OpenQA.Selenium.Appium.iOS;
using OpenQA.Selenium.Appium.Mac;
using OpenQA.Selenium.Appium.Windows;

namespace SoundTouchMaui.UITests;

public sealed class AppFixture : IAsyncLifetime
{
    private static readonly HttpClient HttpClient = new();
    private Process? _appiumProcess;
    private bool _ownsAppiumProcess;

    public AppiumDriver Driver { get; private set; } = null!;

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
            await ResetAppStateAsync();
        }

        var options = new AppiumOptions();
        options.AddAdditionalAppiumOption("newCommandTimeout", 120);

        switch (UiTestEnvironment.Platform)
        {
            case UiTestPlatform.Android:
                options.PlatformName = "Android";
                options.AutomationName = "UIAutomator2";
                // "app" is a reserved capability — set it via the App property, not
                // AddAdditionalAppiumOption (which throws for reserved names).
                options.App = UiTestEnvironment.AndroidApkPath;
                options.AddAdditionalAppiumOption("appPackage", UiTestEnvironment.AppPackageId);
                // noReset=true keeps the installed APK between restarts; state is cleared
                // explicitly via ResetAppStateAsync (adb pm clear).
                options.AddAdditionalAppiumOption("noReset", true);
                options.AddAdditionalAppiumOption("uiautomator2ServerInstallTimeout", 60000);
                options.AddAdditionalAppiumOption("adbExecTimeout", 60000);
                options.AddAdditionalAppiumOption("androidInstallTimeout", 90000);
                Driver = new AndroidDriver(
                    new Uri($"http://127.0.0.1:{UiTestEnvironment.AppiumPort}"),
                    options
                );
                break;

            case UiTestPlatform.Windows:
                options.PlatformName = "Windows";
                options.AutomationName = "Windows";
                options.App = UiTestEnvironment.WindowsExePath;
                Driver = new WindowsDriver(
                    new Uri($"http://127.0.0.1:{UiTestEnvironment.AppiumPort}"),
                    options
                );
                break;

            case UiTestPlatform.iOS:
                options.PlatformName = "iOS";
                options.AutomationName = "XCUITest";
                options.App = UiTestEnvironment.IosAppPath;
                if (!string.IsNullOrEmpty(UiTestEnvironment.IosSimulatorUdid))
                {
                    options.AddAdditionalAppiumOption("udid", UiTestEnvironment.IosSimulatorUdid);
                }
                // noReset=true keeps the installed app between restarts; state is cleared
                // explicitly via ResetAppStateAsync (xcrun simctl spawn defaults delete).
                options.AddAdditionalAppiumOption("noReset", true);
                Driver = new IOSDriver(
                    new Uri($"http://127.0.0.1:{UiTestEnvironment.AppiumPort}"),
                    options
                );
                break;

            default: // Mac
                options.PlatformName = "mac";
                options.AutomationName = "mac2";
                options.AddAdditionalAppiumOption("appPath", UiTestEnvironment.AppBundlePath);
                options.AddAdditionalAppiumOption("bundleId", UiTestEnvironment.AppPackageId);
                Driver = new MacDriver(
                    new Uri($"http://127.0.0.1:{UiTestEnvironment.AppiumPort}"),
                    options
                );
                break;
        }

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

        // If we already started a process that is still running, wait for it to
        // become ready rather than returning immediately. Returning early here
        // could cause MacDriver creation to race against Appium's startup.
        if (_appiumProcess is { HasExited: false })
        {
            var readyDeadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < readyDeadline)
            {
                if (await IsAppiumReadyAsync())
                {
                    return;
                }

                await Task.Delay(500);
            }

            throw new TimeoutException(
                "Appium process is running but did not become ready within 30 seconds."
            );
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
                CreateNoWindow = true,
            },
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
                "Failed to start Appium. Install it with `npm install -g appium` and the "
                    + "appropriate driver for your platform. "
                    + "See CONTRIBUTING.md for the full UI-test setup.",
                ex
            );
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
                throw new InvalidOperationException(
                    $"Appium exited before becoming ready. {error}".Trim()
                );
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("Appium did not start within 30 seconds.");
    }

    private static async Task<bool> IsAppiumReadyAsync()
    {
        try
        {
            using var response = await HttpClient.GetAsync(
                $"http://127.0.0.1:{UiTestEnvironment.AppiumPort}/status"
            );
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

    private static async Task ResetAppStateAsync()
    {
        switch (UiTestEnvironment.Platform)
        {
            case UiTestPlatform.Android:
                await ResetAndroidAppStateAsync();
                break;
            case UiTestPlatform.Windows:
                ResetWindowsAppState();
                break;
            case UiTestPlatform.iOS:
                ResetIosAppState();
                break;
            default:
                ResetMacAppState();
                break;
        }
    }

    private static async Task ResetAndroidAppStateAsync()
    {
        // Clear all app data (SharedPreferences, databases, cache) using ADB.
        // This is the Android equivalent of the Mac 'defaults delete' approach.
        var startInfo = new ProcessStartInfo
        {
            FileName = "adb",
            Arguments = $"shell pm clear {UiTestEnvironment.AppPackageId}",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is not null)
            {
                await process.WaitForExitAsync();
            }
        }
        catch
        {
            // Best-effort: adb may not be on PATH in all local environments.
        }
    }

    private static void ResetWindowsAppState()
    {
        // MAUI unpackaged apps store Preferences in the WinAppSDK local data folder.
        // Best-effort: on a fresh CI runner there is no prior state to clear.
        var localAppData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData
        );

        // Try the most likely location for MAUI unpackaged Windows preferences.
        TryDelete(Path.Combine(localAppData, UiTestEnvironment.AppPackageId, "preferences.json"));
    }

    private static void ResetIosAppState()
    {
        // Clear the saved host/port preferences inside the iOS Simulator using
        // `xcrun simctl spawn`. This mirrors the Mac `defaults delete` approach.
        var target = string.IsNullOrEmpty(UiTestEnvironment.IosSimulatorUdid)
            ? "booted"
            : UiTestEnvironment.IosSimulatorUdid;
        var bundleId = UiTestEnvironment.AppPackageId;
        TryRunProcess(
            "xcrun",
            "simctl",
            "spawn",
            target,
            "defaults",
            "delete",
            bundleId,
            "soundtouch.host"
        );
        TryRunProcess(
            "xcrun",
            "simctl",
            "spawn",
            target,
            "defaults",
            "delete",
            bundleId,
            "soundtouch.port"
        );
    }

    private static void ResetMacAppState()
    {
        // Critical safety: the app persists `soundtouch.host` / `soundtouch.port` in its sandbox
        // Preferences plist. If a developer has ever connected to a real Bose speaker, the app
        // will auto-connect to that saved IP on launch — UI tests must never touch the real
        // device. Wipe those keys through `defaults`, which goes through cfprefsd and
        // invalidates its in-memory cache (a raw file delete can be undone by cfprefsd
        // flushing its cache).
        var bundleId = UiTestEnvironment.AppPackageId;
        TryRunDefaults("delete", bundleId, "soundtouch.host");
        TryRunDefaults("delete", bundleId, "soundtouch.port");

        // Belt-and-braces: also remove the plist files in case `defaults` isn't available.
        // The container directory has restrictive ACLs but the inner plist is owner-writable.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var containerRoot = Path.Combine(home, "Library", "Containers", bundleId);
        TryDelete(
            Path.Combine(containerRoot, "Data", "Library", "Preferences", $"{bundleId}.plist")
        );
        TryDelete(Path.Combine(home, "Library", "Preferences", $"{bundleId}.plist"));

        TryDeleteDirectoryContents(Path.Combine(containerRoot, "Data", "Library", "Caches"));
        TryDeleteDirectoryContents(Path.Combine(home, "Library", "Caches", bundleId));
    }

    private static void TryRunDefaults(params string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "defaults",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            process?.WaitForExit(5_000);
        }
        catch
        {
            // `defaults` is best-effort; the file-level delete still applies.
        }
    }

    private static void TryRunProcess(string fileName, params string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            process?.WaitForExit(5_000);
        }
        catch
        {
            // Best-effort — the process may not be available in all environments.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        { /* sandbox ACLs — best-effort */
        }
        catch (UnauthorizedAccessException)
        { /* sandbox ACLs — best-effort */
        }
    }

    private static void TryDeleteDirectoryContents(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return;
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(path))
            {
                try
                {
                    if (Directory.Exists(entry))
                    {
                        Directory.Delete(entry, recursive: true);
                    }
                    else
                    {
                        File.Delete(entry);
                    }
                }
                catch (IOException)
                { /* sandbox ACLs — best-effort */
                }
                catch (UnauthorizedAccessException)
                { /* sandbox ACLs — best-effort */
                }
            }
        }
        catch (IOException)
        { /* sandbox ACLs — best-effort */
        }
        catch (UnauthorizedAccessException)
        { /* sandbox ACLs — best-effort */
        }
    }
}
