namespace MobileBenchmark;

/// <summary>The native modal page Error Recovery presents to confirm the destructive action, upstream's confirm <c>Modal</c>.</summary>
public partial class ConfirmDeleteSheet : ContentPage
{
    private readonly Action _deleted;

    public ConfirmDeleteSheet(Action deleted)
    {
        _deleted = deleted;
        InitializeComponent();
    }

    private async void OnCancel(object? sender, EventArgs e) => await Navigation.PopModalAsync();

    private async void OnDelete(object? sender, EventArgs e)
    {
        await Navigation.PopModalAsync();
        _deleted();
    }
}
