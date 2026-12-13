namespace MobileBenchmark;

/// <summary>
/// Upstream's Flattened Registration Form scenario, distilled from a production registration screen: the whole scrollable
/// form sits in one <see cref="MergedStack"/>, so every field, label and button is one accessibility node and none has an
/// id. The agent taps each field from vision and types into whatever holds focus, across roughly two screens of content.
/// </summary>
public partial class FlattenedForm : ContentPage
{
    private bool _submitted;

    public FlattenedForm()
    {
        InitializeComponent();
    }

    private bool FirstNameValid => IsValid(FirstName.Text, v => v.Trim().Length > 0);

    private bool LastNameValid => IsValid(LastName.Text, v => v.Trim().Length > 0);

    private bool EmailValid => IsValid(Email.Text, v => v.Trim().Contains('@') && v.Trim().Length >= 3);

    private bool PasswordValid => IsValid(Password.Text, v => v.Length >= 8);

    /// <summary>
    /// Validates one field the same way on every run so failures are deterministic: names must be non-empty, the email needs
    /// an "@", and the password needs at least 8 characters.
    /// </summary>
    private static bool IsValid(string? value, Func<string, bool> rule) => rule(value ?? "");

    private void OnCreateAccount(object? sender, EventArgs e)
    {
        _submitted = true;
        Refresh();
        if (!FirstNameValid || !LastNameValid || !EmailValid || !PasswordValid)
        {
            return;
        }

        FormSection.IsVisible = false;
        SuccessSection.IsVisible = true;
    }

    private void OnTextChanged(object? sender, TextChangedEventArgs e) => Refresh();

    /// <summary>Upstream shows a field's error only once the form was submitted, and keeps it in step with the field.</summary>
    private void Refresh()
    {
        FirstNameError.IsVisible = _submitted && !FirstNameValid;
        LastNameError.IsVisible = _submitted && !LastNameValid;
        EmailError.IsVisible = _submitted && !EmailValid;
        PasswordError.IsVisible = _submitted && !PasswordValid;
    }
}
