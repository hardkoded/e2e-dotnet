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
}
