namespace MobileBenchmark;

/// <summary>Upstream's Modal Flow scenario: a native modal page, then a native alert whose Confirm closes the modal and completes the flow.</summary>
public partial class ModalFlow : ContentPage
{
    public ModalFlow()
    {
        InitializeComponent();
    }

    // Presents the modal page; completing it there moves this screen into the success state.
    private async void OnOpenModal(object? sender, EventArgs e) =>
        await Navigation.PushModalAsync(
            new ModalFlowSheet(() =>
            {
                OpenModal.IsVisible = false;
                Success.IsVisible = true;
            })
        );
}
