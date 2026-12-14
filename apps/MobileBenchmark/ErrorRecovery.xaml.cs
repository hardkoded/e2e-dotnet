namespace MobileBenchmark;

/// <summary>
/// Upstream's Error Recovery scenario: the first load always fails with a retryable error banner, the retry always
/// succeeds, and finishing the flow requires confirming a destructive action through a native modal page.
/// </summary>
public partial class ErrorRecovery : ContentPage
{
    private const int LoadMs = 1500;

    private int _attempts;

    public ErrorRecovery()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        LoadingState.IsVisible = true;
        ErrorState.IsVisible = false;
        await Task.Delay(LoadMs);
        _attempts++;
        LoadingState.IsVisible = false;
        // The second attempt deterministically succeeds.
        LoadedState.IsVisible = _attempts >= 2;
        ErrorState.IsVisible = _attempts < 2;
    }

    private async void OnRetry(object? sender, EventArgs e) => await LoadAsync();

    private async void OnDeleteDraft(object? sender, EventArgs e) =>
        await Navigation.PushModalAsync(
            new ConfirmDeleteSheet(() =>
            {
                Drafts.IsVisible = false;
                Success.IsVisible = true;
            })
        );
}
