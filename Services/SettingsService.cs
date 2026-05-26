namespace SoundTouchMaui.Services;

public static class SettingsService
{
    private const string HostKey = "soundtouch.host";
    private const string PortKey = "soundtouch.port";
    private const string ConfiguredKey = "soundtouch.configured";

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
}
