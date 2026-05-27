using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SoundTouchMaui.ViewModels;

public partial class AboutViewModel : ObservableObject
{
    public string AppName => AppInfo.Current.Name;
    public string Version => $"{AppInfo.Current.VersionString} (build {AppInfo.Current.BuildString})";
    public string RepoUrl => "https://github.com/sander1095/soundtouch-maui";
    public string UpstreamUrl => "https://github.com/gesellix/Bose-SoundTouch";

    [RelayCommand]
    private async Task OpenRepoAsync() => await Launcher.OpenAsync(RepoUrl);

    [RelayCommand]
    private async Task OpenUpstreamAsync() => await Launcher.OpenAsync(UpstreamUrl);
}
