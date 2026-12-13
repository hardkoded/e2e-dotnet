namespace MobileBenchmark;

/// <summary>
/// Upstream's Async States scenario: wait out the initial loading screen, pull to refresh to reveal
/// the claim button, then claim through a transient toast into the success state.
/// </summary>
public partial class AsyncStates : ContentPage
{
    private const int InitialLoadMilliseconds = 2000;
    private const int RefreshMilliseconds = 1200;
    private const int ToastMilliseconds = 2500;

    public AsyncStates()
    {
        InitializeComponent();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        await Task.Delay(InitialLoadMilliseconds);
        LoadingSection.IsVisible = false;
        ContentSection.IsVisible = true;
    }

    private async void OnRewardRefreshing(object? sender, EventArgs e)
    {
        await Task.Delay(RefreshMilliseconds);
        RewardRefresh.IsRefreshing = false;
        Hint.IsVisible = false;
        ClaimButton.IsVisible = true;
    }

    private async void OnClaimClicked(object? sender, EventArgs e)
    {
        Toast.IsVisible = true;
        await Task.Delay(ToastMilliseconds);
        Toast.IsVisible = false;
        ClaimButton.IsVisible = false;
        Success.IsVisible = true;
    }
}
