namespace MobileBenchmark;

/// <summary>
/// Upstream's Flattened Login scenario: the credential-filling variant of the flattened drill. Both inputs and the button sit
/// in one <see cref="MergedStack"/> with no ids, so the agent taps each field from vision and types into whatever holds
/// focus, then reads the success from pixels.
/// </summary>
public partial class FlattenedLogin : ContentPage
{
    private const string ValidEmail = "tester@tester.army";
    private const string ValidPassword = "benchmark123";

    public FlattenedLogin()
    {
        InitializeComponent();
    }

    /// <summary>Validates the credentials against the hardcoded benchmark account and moves the screen into the logged-in state on a match.</summary>
    private void OnSubmit(object? sender, EventArgs e)
    {
        var email = Email.Text ?? "";
        var password = Password.Text ?? "";
        var error =
            !email.Contains('@') ? "Enter a valid email address"
            : password.Length < 8 ? "Password must be at least 8 characters"
            : email != ValidEmail || password != ValidPassword ? "Invalid credentials"
            : null;
        Error.Text = error;
        Error.IsVisible = error is not null;
        if (error is not null)
        {
            return;
        }

        FormSection.IsVisible = false;
        SuccessSection.IsVisible = true;
    }
}
