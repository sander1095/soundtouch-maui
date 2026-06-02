using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui.Pages;

public partial class BrowsePage : ContentPage
{
    // Below this width the sidebar collapses (column 0 → 0px) and a
    // compact source toggle takes its place above the search bar.
    private const double SidebarBreakpoint = 780;

    private readonly BrowseViewModel _vm;
    private bool _isWideLayout;
    private bool _layoutInitialized;

    public BrowsePage(BrowseViewModel vm)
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
        await _vm.LoadInitialAsync();
    }

    private void OnPageSizeChanged(object? sender, EventArgs e)
    {
        ApplyAdaptiveLayout(Width);
    }

    private void ApplyAdaptiveLayout(double width)
    {
        if (width <= 0)
            return;
        var wide = width >= SidebarBreakpoint;
        if (_layoutInitialized && wide == _isWideLayout)
            return;
        _isWideLayout = wide;
        _layoutInitialized = true;

        if (wide)
        {
            // 240px sidebar + flexible main pane.
            RootGrid.ColumnDefinitions[0].Width = new GridLength(240, GridUnitType.Absolute);
            SidebarCard.IsVisible = true;
            NarrowSourceToggle.IsVisible = false;
        }
        else
        {
            // Collapse the sidebar column to zero and show the compact
            // source toggle inside the main pane instead.
            RootGrid.ColumnDefinitions[0].Width = new GridLength(0, GridUnitType.Absolute);
            SidebarCard.IsVisible = false;
            NarrowSourceToggle.IsVisible = true;
        }
    }
}
