using System.Diagnostics;
using System.Net.Http;
using System.Xml.Linq;

namespace SoundTouchMaui.UITests;

public sealed class EmulatorFixture : IAsyncLifetime
{
    private static readonly HttpClient HttpClient = new();
    private static readonly SemaphoreSlim StartGate = new(1, 1);
    private static Process? s_emulatorProcess;

    public int HttpPort => UiTestEnvironment.HttpPort;
    public int WsPort => UiTestEnvironment.WsPort;

    public Task InitializeAsync() => EnsureStartedAsync();

    public Task<string> GetInfoXmlAsync() => GetXmlAsync("/info");

    public Task<string> GetNowPlayingXmlAsync() => GetXmlAsync("/now_playing");

    public Task<string> GetVolumeXmlAsync() => GetXmlAsync("/volume");

    public async Task<XDocument> GetInfoDocumentAsync() => XDocument.Parse(await GetInfoXmlAsync());

    public async Task<XDocument> GetNowPlayingDocumentAsync() => XDocument.Parse(await GetNowPlayingXmlAsync());

    public async Task<XDocument> GetVolumeDocumentAsync() => XDocument.Parse(await GetVolumeXmlAsync());

    public async Task DisposeAsync()
    {
        await StartGate.WaitAsync();
        try
        {
            if (s_emulatorProcess is { HasExited: false })
            {
                s_emulatorProcess.Kill(entireProcessTree: true);
                s_emulatorProcess.WaitForExit(5_000);
            }

            s_emulatorProcess?.Dispose();
            s_emulatorProcess = null;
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
                    Arguments = $"run --project \"{UiTestEnvironment.EmulatorProjectPath}\" -- --http-port {UiTestEnvironment.HttpPort} --ws-port {UiTestEnvironment.WsPort}",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = UiTestEnvironment.RepositoryRoot,
                    Environment =
                    {
                        ["ASPNETCORE_ENVIRONMENT"] = "Development"
                    }
                }
            };

            try
            {
                if (!s_emulatorProcess.Start())
                {
                    throw new InvalidOperationException("Failed to start the SoundTouch emulator process.");
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Failed to start the SoundTouch emulator process.", ex);
            }

            _ = s_emulatorProcess.StandardOutput.ReadLineAsync();
            _ = s_emulatorProcess.StandardError.ReadLineAsync();

            await WaitUntilReadyAsync();
        }
        finally
        {
            StartGate.Release();
        }
    }

    private static Task<string> GetXmlAsync(string path)
        => HttpClient.GetStringAsync($"http://127.0.0.1:{UiTestEnvironment.HttpPort}{path}");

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
                throw new InvalidOperationException($"Emulator exited before becoming ready. {error}".Trim());
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("Emulator did not start within 30 seconds.");
    }

    private static async Task<bool> IsReadyAsync()
    {
        try
        {
            using var response = await HttpClient.GetAsync($"http://127.0.0.1:{UiTestEnvironment.HttpPort}/info");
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
    public const int WsPort = 8080;
    public const int AppiumPort = 4723;
    public const string BundleId = "com.stenbrinke.aftertouchmobile";

    private static string? s_repositoryRoot;

    public static string RepositoryRoot => s_repositoryRoot ??= FindRepositoryRoot();

    public static string EmulatorProjectPath => Path.Combine(RepositoryRoot, "src", "SoundTouchMaui.Emulator", "SoundTouchMaui.Emulator.csproj");

    public static string AppBundlePath => Path.Combine(
        RepositoryRoot,
        "src",
        "SoundTouch.Maui",
        "bin",
        "Debug",
        "net10.0-maccatalyst",
        "maccatalyst-arm64",
        "SoundTouchMaui.app");

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SoundTouchMaui.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root from the UI test output directory.");
    }
}
