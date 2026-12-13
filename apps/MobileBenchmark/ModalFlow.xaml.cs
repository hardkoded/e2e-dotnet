namespace MobileBenchmark;

/// <summary>
/// Upstream's Modal Flow scenario: open a modal, then confirm through the platform's native alert,
/// which closes the modal and lands on the success state.
/// </summary>
public partial class ModalFlow : ContentPage
{
    public ModalFlow()
    {
        InitializeComponent();
    }

    private void OnOpenModalClicked(object? sender, EventArgs e) => ModalOverlay.IsVisible = true;

    private void OnCloseModalClicked(object? sender, EventArgs e) => ModalOverlay.IsVisible = false;

    private async void OnContinueClicked(object? sender, EventArgs e)
    {
        var confirmed = await DisplayAlertAsync(
            "Confirm action",
            "Do you want to complete this flow?",
            "Confirm",
            "Cancel"
        );
        if (confirmed)
        {
            ModalOverlay.IsVisible = false;
            OpenModalButton.IsVisible = false;
            Success.IsVisible = true;
        }
    }
}
