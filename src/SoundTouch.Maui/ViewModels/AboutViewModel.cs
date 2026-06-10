using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.ViewModels;

public partial class AboutViewModel : ObservableObject
{
    public string AppName => AppInfo.Current.Name;
    public string Version =>
        $"{AppInfo.Current.VersionString} (build {AppInfo.Current.BuildString})";
    public string RepoUrl => "https://github.com/sander1095/soundtouch-maui";
    public string UpstreamUrl => "https://github.com/gesellix/Bose-SoundTouch";

    public List<string> ThemeOptions { get; } = new() { "System", "Light", "Dark" };

    [ObservableProperty]
    public partial string SelectedTheme { get; set; } =
        SettingsService.Theme switch
        {
            AppTheme.Light => "Light",
            AppTheme.Dark => "Dark",
            _ => "System",
        };

    partial void OnSelectedThemeChanged(string value)
    {
        var theme = value switch
        {
            "Light" => AppTheme.Light,
            "Dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified,
        };
        SettingsService.Theme = theme;
        if (Application.Current is { } app)
        {
            app.UserAppTheme = theme;
        }
    }

    [RelayCommand]
    private async Task OpenRepoAsync() => await Launcher.OpenAsync(RepoUrl);

    [RelayCommand]
    private async Task OpenUpstreamAsync() => await Launcher.OpenAsync(UpstreamUrl);
}
