using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Controls;

/// <summary>
/// The volume bar that appears when the hardware volume keys are used.
/// Sits on top of a page's content and never takes input; the shared
/// <see cref="VolumeHudState"/> decides when it is up.
/// </summary>
public partial class VolumeOverlay : ContentView
{
    private const uint FadeInMs = 120;
    private const uint FadeOutMs = 250;

    private readonly VolumeHudState? _state;

    public VolumeOverlay()
    {
        InitializeComponent();

        // Constructed by XAML, so the container can't inject it — take
        // the shared instance off the app's service provider instead.
        _state = IPlatformApplication.Current?.Services.GetService<VolumeHudState>();
        BindingContext = _state;

        if (_state is not null)
            _state.PropertyChanged += OnStateChanged;
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VolumeHudState.IsVisible) || _state is null)
            return;

        _ = _state.IsVisible ? FadeInAsync() : FadeOutAsync();
    }

    private async Task FadeInAsync()
    {
        IsVisible = true;
        await this.FadeToAsync(1, FadeInMs, Easing.CubicOut);
    }

    private async Task FadeOutAsync()
    {
        await this.FadeToAsync(0, FadeOutMs, Easing.CubicIn);

        // A press during the fade-out brings it straight back; don't
        // collapse it out from under the new value.
        if (_state?.IsVisible != true)
            IsVisible = false;
    }
}
