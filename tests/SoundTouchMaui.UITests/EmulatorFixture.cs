using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Xml.Linq;

namespace SoundTouchMaui.UITests;

public sealed class EmulatorFixture : IAsyncLifetime
{
    private static readonly HttpClient HttpClient = new();
    private static readonly SemaphoreSlim StartGate = new(1, 1);
    private static Process? s_emulatorProcess;
    private static bool s_ownsEmulatorProcess;

    public int HttpPort => UiTestEnvironment.HttpPort;
    public int WsPort => UiTestEnvironment.WsPort;

    public Task InitializeAsync() => EnsureStartedAsync();

    public Task<string> GetInfoXmlAsync() => GetXmlAsync("/info");

    public Task<string> GetNowPlayingXmlAsync() => GetXmlAsync("/now_playing");

    public Task<string> GetVolumeXmlAsync() => GetXmlAsync("/volume");

    public async Task<XDocument> GetInfoDocumentAsync() => XDocument.Parse(await GetInfoXmlAsync());

    public async Task<XDocument> GetNowPlayingDocumentAsync() =>
        XDocument.Parse(await GetNowPlayingXmlAsync());

    public async Task<XDocument> GetVolumeDocumentAsync() =>
        XDocument.Parse(await GetVolumeXmlAsync());

    /// <summary>
    /// Forces the emulator into a known starting state for the next test:
    /// volume = 1 (so any accidental real-speaker run is inaudible), power = STANDBY.
    /// Safe to call between tests for isolation.
    /// </summary>
    public async Task ResetSpeakerStateAsync()
    {
        await SetVolumeAsync(1);

        if (!await IsStandbyAsync())
        {
            await PressKeyAsync("POWER");
            for (var attempt = 0; attempt < 20; attempt++)
            {
                if (await IsStandbyAsync())
                {
                    return;
                }

                await Task.Delay(150);
            }
        }
    }

    public async Task SetVolumeAsync(int level)
    {
        var clamped = Math.Clamp(level, 0, 100);
        using var content = new StringContent(
            $"<volume>{clamped}</volume>",
            Encoding.UTF8,
            "application/xml"
        );
        using var response = await HttpClient.PostAsync(
            $"http://127.0.0.1:{UiTestEnvironment.HttpPort}/volume",
            content
        );
        response.EnsureSuccessStatusCode();
    }

    public async Task PressKeyAsync(string keyName)
    {
        using var content = new StringContent(
            $"<key state=\"press\" sender=\"UITest\">{keyName}</key>",
            Encoding.UTF8,
            "application/xml"
        );
        using var response = await HttpClient.PostAsync(
            $"http://127.0.0.1:{UiTestEnvironment.HttpPort}/key",
            content
        );
        response.EnsureSuccessStatusCode();
    }

    private async Task<bool> IsStandbyAsync()
    {
        var document = await GetNowPlayingDocumentAsync();
        return string.Equals(
            document.Root?.Attribute("source")?.Value,
            "STANDBY",
            StringComparison.OrdinalIgnoreCase
        );
    }

    public async Task DisposeAsync()
    {
        await StartGate.WaitAsync();
        try
        {
            if (s_ownsEmulatorProcess && s_emulatorProcess is { HasExited: false })
            {
                s_emulatorProcess.Kill(entireProcessTree: true);
                s_emulatorProcess.WaitForExit(5_000);
            }

            s_emulatorProcess?.Dispose();
            s_emulatorProcess = null;
            s_ownsEmulatorProcess = false;
        }
        finally
        {
            StartGate.Release();
        }
    }

    internal static async Task EnsureStartedAsync()
    {
        await StartGate.WaitAsync();
        try
        {
            if (await IsReadyAsync())
            {
                // An emulator was started externally (e.g. by CI) — adopt it without taking ownership.
                return;
            }

            if (s_emulatorProcess is { HasExited: false })
            {
                s_emulatorProcess.Kill(entireProcessTree: true);
                s_emulatorProcess.WaitForExit(5_000);
            }

            s_emulatorProcess?.Dispose();
            s_emulatorProcess = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments =
                        $"run --project \"{UiTestEnvironment.EmulatorProjectPath}\" -- --http-port {UiTestEnvironment.HttpPort} --ws-port {UiTestEnvironment.WsPort}",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = UiTestEnvironment.RepositoryRoot,
                    Environment = { ["ASPNETCORE_ENVIRONMENT"] = "Development" },
                },
            };

            try
            {
                if (!s_emulatorProcess.Start())
                {
                    throw new InvalidOperationException(
                        "Failed to start the SoundTouch emulator process."
                    );
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "Failed to start the SoundTouch emulator process.",
                    ex
                );
            }

            s_ownsEmulatorProcess = true;
            _ = s_emulatorProcess.StandardOutput.ReadLineAsync();
            _ = s_emulatorProcess.StandardError.ReadLineAsync();

            await WaitUntilReadyAsync();
        }
        finally
        {
            StartGate.Release();
        }
    }

    private static Task<string> GetXmlAsync(string path) =>
        HttpClient.GetStringAsync($"http://127.0.0.1:{UiTestEnvironment.HttpPort}{path}");

    private static async Task WaitUntilReadyAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (await IsReadyAsync())
            {
                return;
            }

            if (s_emulatorProcess is { HasExited: true } exited)
            {
                var error = await exited.StandardError.ReadToEndAsync();
                throw new InvalidOperationException(
                    $"Emulator exited before becoming ready. {error}".Trim()
                );
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("Emulator did not start within 30 seconds.");
    }

    private static async Task<bool> IsReadyAsync()
    {
        try
        {
            using var response = await HttpClient.GetAsync(
                $"http://127.0.0.1:{UiTestEnvironment.HttpPort}/info"
            );
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}

internal static class UiTestEnvironment
{
    public const int HttpPort = 18090;

    // The MAUI app hardcodes ws://{host}:8080 — keep this aligned so the speaker emulator
    // accepts WebSocket connections from the real app binary.
    public const int WsPort = 8080;

    public const int AppiumPort = 4723;
    public const string BundleId = "com.stenbrinke.aftertouchmobile";

    private static string? s_repositoryRoot;
    private static string? s_appBundlePath;

    public static string RepositoryRoot => s_repositoryRoot ??= FindRepositoryRoot();

    public static string EmulatorProjectPath =>
        Path.Combine(
            RepositoryRoot,
            "src",
            "SoundTouchMaui.Emulator",
            "SoundTouchMaui.Emulator.csproj"
        );

    /// <summary>
    /// Located dynamically because the bundle name reflects the project's <c>ApplicationTitle</c>
    /// (currently "AfterTouch.app"), which can drift from the project file name.
    /// </summary>
    public static string AppBundlePath => s_appBundlePath ??= FindAppBundle();

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SoundTouchMaui.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName
            ?? throw new DirectoryNotFoundException(
                "Could not locate the repository root from the UI test output directory."
            );
    }

    private static string FindAppBundle()
    {
        // Search all RID sub-folders (arm64, x64, …) so the fixture works regardless
        // of which architecture was used to build the Mac Catalyst app.
        var maccatalystDir = Path.Combine(
            RepositoryRoot,
            "src",
            "SoundTouch.Maui",
            "bin",
            "Debug",
            "net10.0-maccatalyst"
        );

        if (!Directory.Exists(maccatalystDir))
        {
            throw new DirectoryNotFoundException(
                $"Mac Catalyst output directory not found at {maccatalystDir}. Build it with: "
                    + "dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst /p:_RequireCodeSigning=false"
            );
        }

        var bundles = Directory
            .EnumerateDirectories(maccatalystDir, "*.app", SearchOption.AllDirectories)
            .Where(p => !p.Contains("/publish/"))
            .ToList();

        if (bundles.Count == 0)
        {
            throw new FileNotFoundException(
                $"No .app bundle found under {maccatalystDir}. Build the Mac Catalyst target before running UI tests.",
                maccatalystDir
            );
        }

        if (bundles.Count > 1)
        {
            throw new InvalidOperationException(
                $"Found multiple .app bundles under {maccatalystDir}: {string.Join(", ", bundles.Select(Path.GetFileName))}. "
                    + "Clean the bin directory and rebuild."
            );
        }

        return bundles[0];
    }
}
