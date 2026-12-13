namespace MobileBenchmark;

/// <summary>Upstream's Text Input Variations scenario: a username, a secure PIN and a multiline note unlock the submit button.</summary>
public partial class TextInputs : ContentPage
{
    private const int MinNotesLength = 10;

    public TextInputs()
    {
        InitializeComponent();
        Update();
    }

    private void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        // The PIN keeps its digits only, as upstream's onChangeText does.
        var pin = new string((Pin.Text ?? "").Where(char.IsAsciiDigit).ToArray());
        if (pin != Pin.Text)
        {
            Pin.Text = pin;
            return;
        }

        Update();
    }

    private void Update()
    {
        var notes = Notes.Text ?? "";
        NotesLabel.Text = $"Notes (multiline, min {MinNotesLength} chars) — {notes.Length}/{MinNotesLength}";
        Submit.IsEnabled =
            (Username.Text ?? "").Length >= 3 && (Pin.Text ?? "").Length == 4 && notes.Length >= MinNotesLength;
    }

    private void OnSubmit(object? sender, EventArgs e)
    {
        FormSection.IsVisible = false;
        Success.IsVisible = true;
    }
}
