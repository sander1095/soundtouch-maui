namespace SoundTouchMaui.Services;

public static class SettingsService
{
    private const string HostKey = "soundtouch.host";
    private const string PortKey = "soundtouch.port";
    private const string ConfiguredKey = "soundtouch.configured";
    private const string ThemeKey = "soundtouch.theme";

    public const string DefaultHost = "192.168.178.31";
    public const int DefaultPort = 8090;

    public static string Host
    {
        get => Preferences.Default.Get(HostKey, DefaultHost);
        set => Preferences.Default.Set(HostKey, value);
    }

    public static int Port
    {
        get => Preferences.Default.Get(PortKey, DefaultPort);
        set => Preferences.Default.Set(PortKey, value);
    }

    public static bool IsConfigured
    {
        get => Preferences.Default.Get(ConfiguredKey, false);
        set => Preferences.Default.Set(ConfiguredKey, value);
    }

    // Persisted user theme preference: "System" | "Light" | "Dark".
    // Returns AppTheme.Unspecified for System (match OS), or
    // AppTheme.Light / AppTheme.Dark for explicit overrides.
    public static AppTheme Theme
    {
        get => Preferences.Default.Get(ThemeKey, "System") switch
        {
            "Light" => AppTheme.Light,
            "Dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified,
        };
        set => Preferences.Default.Set(ThemeKey, value switch
        {
            AppTheme.Light => "Light",
            AppTheme.Dark => "Dark",
            _ => "System",
        });
    }
}
