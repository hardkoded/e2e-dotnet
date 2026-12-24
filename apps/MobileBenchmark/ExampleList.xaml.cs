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

    private async void OnModalFlowClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ModalFlow));

    private async void OnBottomTabsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//BottomTabs");

    private async void OnTextInputsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(TextInputs));

    private async void OnDebouncedSearchClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(DebouncedSearch));

    private async void OnErrorRecoveryClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ErrorRecovery));

    private async void OnChoiceControlsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ChoiceControls));

    private async void OnBrokenAccessibilityClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(BrokenAccessibility));

    private async void OnVisionOnlyClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(VisionOnly));

    private async void OnFlattenedFormClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(FlattenedForm));

    private async void OnFlattenedLoginClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(FlattenedLogin));

    private async void OnPermissionPromptClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(PermissionPrompt));

    private async void OnPhotoPickerClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(PhotoPicker));

    private async void OnApplePayClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ApplePay));

    private async void OnApplePayBillingAddressClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ApplePayBillingAddress));

    private async void OnTapAfterScrollClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(TapAfterScroll));

    private async void OnStackTransitionsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//StackTransitions");
}
