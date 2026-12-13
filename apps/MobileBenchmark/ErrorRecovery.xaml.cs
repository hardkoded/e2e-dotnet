namespace MobileBenchmark;

/// <summary>
/// Upstream's Error Recovery scenario: the first load always fails with a retryable error banner, the
/// retry always succeeds, and finishing requires confirming a destructive delete through a modal.
/// </summary>
public partial class ErrorRecovery : ContentPage
{
    private const int LoadMilliseconds = 1500;

    private int _attempts;

    public ErrorRecovery()
    {
        InitializeComponent();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        ShowSection(LoadingSection);
        await Task.Delay(LoadMilliseconds);
        _attempts++;
        ShowSection(_attempts >= 2 ? LoadedSection : ErrorSection);
    }

    private void OnRetryClicked(object? sender, EventArgs e) => _ = LoadAsync();

    private void OnDeleteDraftClicked(object? sender, EventArgs e) => ConfirmOverlay.IsVisible = true;

    private void OnConfirmCancelClicked(object? sender, EventArgs e) => ConfirmOverlay.IsVisible = false;

    private void OnConfirmDeleteClicked(object? sender, EventArgs e)
    {
        ConfirmOverlay.IsVisible = false;
        DeleteDraftButton.IsVisible = false;
        DraftTitle.IsVisible = false;
        DraftRow.IsVisible = false;
        Success.IsVisible = true;
    }

    private void ShowSection(View section)
    {
        LoadingSection.IsVisible = section == LoadingSection;
        ErrorSection.IsVisible = section == ErrorSection;
        LoadedSection.IsVisible = section == LoadedSection;
    }
}
