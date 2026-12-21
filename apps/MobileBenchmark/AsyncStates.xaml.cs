namespace MobileBenchmark;

/// <summary>Upstream's Async States scenario: a loading screen, a pull to refresh that reveals the reward, and a transient toast the claim leaves behind a message for.</summary>
public partial class AsyncStates : ContentPage
{
    private const int InitialLoadMilliseconds = 2000;
    private const int RefreshMilliseconds = 1200;
    private const int ToastMilliseconds = 2500;

    public AsyncStates()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await Task.Delay(InitialLoadMilliseconds);
        LoadingSection.IsVisible = false;
        Refresh.IsVisible = true;
    }

    /// <summary>Simulates a pull-to-refresh fetch that reveals the claim button once the refresh completes.</summary>
    private async void OnRefreshing(object? sender, EventArgs e)
    {
        await Task.Delay(RefreshMilliseconds);
        Refresh.IsRefreshing = false;
        Hint.IsVisible = false;
        Claim.IsVisible = !Success.IsVisible;
    }

    /// <summary>Claims the reward: shows a transient toast, then settles into the persistent success state once the toast is gone.</summary>
    private async void OnClaim(object? sender, EventArgs e)
    {
        Toast.IsVisible = true;
        await Task.Delay(ToastMilliseconds);
        Toast.IsVisible = false;
        Claim.IsVisible = false;
        Success.IsVisible = true;
    }
}
