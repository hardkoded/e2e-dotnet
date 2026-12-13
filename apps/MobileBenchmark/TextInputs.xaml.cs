namespace MobileBenchmark;

/// <summary>
/// Upstream's Text Input Variations scenario: a plain field, a secure numeric PIN that keeps digits
/// only, and a multiline field; the submit button unlocks once every constraint holds.
/// </summary>
public partial class TextInputs : ContentPage
{
    private const int MinNotesLength = 10;

    public TextInputs()
    {
        InitializeComponent();
    }

    private void OnPinChanged(object? sender, TextChangedEventArgs e)
    {
        var digits = new string((e.NewTextValue ?? "").Where(char.IsDigit).ToArray());
        if (Pin.Text != digits)
        {
            Pin.Text = digits;
        }

        UpdateSubmit();
    }

    private void OnInputChanged(object? sender, TextChangedEventArgs e)
    {
        NotesLabel.Text =
            $"Notes (multiline, min {MinNotesLength} chars) — {(Notes.Text ?? "").Length}/{MinNotesLength}";
        UpdateSubmit();
    }

    private void UpdateSubmit() =>
        SubmitButton.IsEnabled =
            (Username.Text ?? "").Length >= 3
            && (Pin.Text ?? "").Length == 4
            && (Notes.Text ?? "").Length >= MinNotesLength;

    private void OnSubmitClicked(object? sender, EventArgs e)
    {
        FormSection.IsVisible = false;
        Success.IsVisible = true;
    }
}
