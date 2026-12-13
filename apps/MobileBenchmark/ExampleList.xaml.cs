namespace MobileBenchmark;

public partial class ExampleList : ContentPage
{
    public ExampleList()
    {
        InitializeComponent();
    }

    private async void OnControlInventoryClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ControlInventory));

    private async void OnLoginFormClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(LoginForm));

    private async void OnSequentialOnboardingClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(SequentialOnboarding));

    private async void OnHugeVirtualizedListClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(HugeVirtualizedList));

    private async void OnInfiniteScrollListClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(InfiniteScrollList));

    private async void OnProductCatalogClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ProductCatalog));

    private async void OnGesturesClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(Gestures));

    private async void OnStickyChromeClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(StickyChrome));

    private async void OnAsyncStatesClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(AsyncStates));

    private async void OnWebViewAccessibilityClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(WebViewAccessibility));
}
