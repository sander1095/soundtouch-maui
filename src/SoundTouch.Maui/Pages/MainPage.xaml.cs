using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui.Pages;

public partial class MainPage : ContentPage
{
    // Width where the player flips from single-column (phone) to a
    // two-column desktop/tablet layout. Below this the page is too narrow
    // for two 280px cards side-by-side with comfortable padding.
    private const double WideBreakpoint = 820;

    private readonly MainViewModel _vm;
    private bool _isWideLayout;
    private bool _layoutInitialized;

    public MainPage(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        SizeChanged += OnPageSizeChanged;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ApplyAdaptiveLayout(Width);
        if (Services.SettingsService.HasSavedConnection)
        {
            await _vm.RefreshAsync();
        }
    }

    private void OnPageSizeChanged(object? sender, EventArgs e)
    {
        ApplyAdaptiveLayout(Width);
    }

    private void ApplyAdaptiveLayout(double width)
    {
        if (width <= 0) return;
        var wide = width >= WideBreakpoint;
        if (_layoutInitialized && wide == _isWideLayout) return;
        _isWideLayout = wide;
        _layoutInitialized = true;

        if (wide)
        {
            // Two-column desktop / tablet layout.
            RootGrid.ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
            };

            // Row 0: header (full width)
            // Row 1: error banner (full width)
            // Row 2: now playing | player
            // Row 3: presets (full width)
            // Row 4: recents (full width)
            PositionCard(HeaderCard, row: 0, column: 0, columnSpan: 2);
            PositionCard(ErrorCard, row: 1, column: 0, columnSpan: 2);
            PositionCard(NowPlayingCard, row: 2, column: 0, columnSpan: 1);
            PositionCard(PlayerCard, row: 2, column: 1, columnSpan: 1);
            PositionCard(PresetsCard, row: 3, column: 0, columnSpan: 2);
            PositionCard(RecentsCard, row: 4, column: 0, columnSpan: 2);
        }
        else
        {
            // Single-column phone layout — each card on its own row.
            RootGrid.ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition(GridLength.Star),
            };

            PositionCard(HeaderCard, row: 0, column: 0, columnSpan: 1);
            PositionCard(ErrorCard, row: 1, column: 0, columnSpan: 1);
            PositionCard(NowPlayingCard, row: 2, column: 0, columnSpan: 1);
            PositionCard(PlayerCard, row: 3, column: 0, columnSpan: 1);
            PositionCard(PresetsCard, row: 4, column: 0, columnSpan: 1);
            PositionCard(RecentsCard, row: 5, column: 0, columnSpan: 1);
        }
    }

    private static void PositionCard(View view, int row, int column, int columnSpan)
    {
        Grid.SetRow(view, row);
        Grid.SetColumn(view, column);
        Grid.SetColumnSpan(view, columnSpan);
    }

    private async void OnVolumeDragCompleted(object? sender, EventArgs e)
    {
        if (sender is Slider slider)
        {
            await _vm.SetVolumeAsync((int)Math.Round(slider.Value));
        }
    }

    private async void OnBassDragCompleted(object? sender, EventArgs e)
    {
        if (sender is Slider slider)
        {
            await _vm.SetBassAsync((int)Math.Round(slider.Value));
        }
    }
}
