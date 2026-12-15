namespace MobileBenchmark;

/// <summary>The native modal page Modal Flow presents, upstream's slide-in <c>Modal</c>. Completing it reports back to the screen.</summary>
public partial class ModalFlowSheet : ContentPage
{
    private readonly Action _completed;

    public ModalFlowSheet(Action completed)
    {
        _completed = completed;
        InitializeComponent();
    }

    private async void OnClose(object? sender, EventArgs e) => await Navigation.PopModalAsync();

    // Presents the platform's alert on top of the modal; accepting it closes the modal and completes the flow.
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

        await Navigation.PopModalAsync();
        _completed();
    }
}
