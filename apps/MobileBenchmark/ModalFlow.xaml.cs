namespace MobileBenchmark;

/// <summary>Upstream's Modal Flow scenario: a modal, then a native alert whose Confirm closes the modal and completes the flow.</summary>
public partial class ModalFlow : ContentPage
{
    public ModalFlow()
    {
        InitializeComponent();
    }

    private void OnOpenModal(object? sender, EventArgs e) => Backdrop.IsVisible = true;

    private void OnClose(object? sender, EventArgs e) => Backdrop.IsVisible = false;

    // Presents the platform's alert on top of the modal; accepting it closes the modal and moves the screen into the success state.
    private async void OnContinue(object? sender, EventArgs e)
    {
        var confirmed = await DisplayAlertAsync(
            "Confirm action",
            "Do you want to complete this flow?",
            "Confirm",
            "Cancel"
        );
        if (!confirmed)
        {
            return;
        }

        Backdrop.IsVisible = false;
        OpenModal.IsVisible = false;
        Success.IsVisible = true;
    }
}
