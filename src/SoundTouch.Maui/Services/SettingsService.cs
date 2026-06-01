namespace SoundTouchMaui.Services;

public static class SettingsService
{
    private const string HostKey = "soundtouch.host";
    private const string PortKey = "soundtouch.port";
    private const string ThemeKey = "soundtouch.theme";

    public static string Host
    {
        get => Preferences.Default.Get(HostKey, string.Empty);
        set
        {
            var host = value.Trim();
            if (string.IsNullOrWhiteSpace(host))
            {
                Preferences.Default.Remove(HostKey);
                return;
            }

            Preferences.Default.Set(HostKey, host);
        }
    }

    public static int? Port
    {
        get =>
            Preferences.Default.ContainsKey(PortKey) ? Preferences.Default.Get(PortKey, 0) : null;
        set
        {
            if (value is null)
            {
                Preferences.Default.Remove(PortKey);
                return;
            }

            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.Value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value.Value, 65535);
            Preferences.Default.Set(PortKey, value.Value);
        }
    }

    public static bool HasSavedConnection =>
        !string.IsNullOrWhiteSpace(Host) && Port is >= 1 and <= 65535;

    // Persisted user theme preference: "System" | "Light" | "Dark".
    // Returns AppTheme.Unspecified for System (match OS), or
    // AppTheme.Light / AppTheme.Dark for explicit overrides.
    public static AppTheme Theme
    {
        get =>
            Preferences.Default.Get(ThemeKey, "System") switch
            {
                "Light" => AppTheme.Light,
                "Dark" => AppTheme.Dark,
                _ => AppTheme.Unspecified,
            };
        set =>
            Preferences.Default.Set(
                ThemeKey,
                value switch
                {
                    AppTheme.Light => "Light",
                    AppTheme.Dark => "Dark",
                    _ => "System",
                }
            );
    }
}
