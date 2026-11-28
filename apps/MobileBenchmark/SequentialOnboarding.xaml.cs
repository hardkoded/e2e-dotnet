using System.Text.RegularExpressions;

namespace MobileBenchmark;

/// <summary>
/// Upstream's Sequential Onboarding scenario, distilled from a real production signup wizard: every step focuses its
/// first field, so the keyboard is open the moment the screen appears and covers Continue, which sits at the bottom.
/// On the name step the second field is low as well, so while the first holds focus the second sits under the keyboard
/// too. The success screen echoes the exact entered values, so a stray character typed by a tap that landed on the
/// keyboard fails the run.
/// </summary>
public partial class SequentialOnboarding : ContentPage
{
    private static readonly Regex s_email = new(
        @"^[^\s@]+@[^\s@]+\.[^\s@]+\z",
        RegexOptions.None,
        TimeSpan.FromSeconds(1)
    );
    private static readonly Regex s_phone = new(@"^0\d{9}\z", RegexOptions.None, TimeSpan.FromSeconds(1));

    private string _step = "email";

    public SequentialOnboarding()
    {
        InitializeComponent();
#if IOS
        // UIKit's scroll view keeps the keyboard up on a drag unless told otherwise; a short drag on this one dismisses it.
        Wizard.HandlerChanged += (_, _) =>
        {
            if (Wizard.Handler?.PlatformView is UIKit.UIScrollView scrollView)
            {
                scrollView.KeyboardDismissMode = UIKit.UIScrollViewKeyboardDismissMode.OnDrag;
            }
        };
#endif
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        FocusStep();
    }

    // Return keeps the keyboard up (upstream: submitBehavior="submit"), so only Continue moves the wizard on.
    private void OnEntryCompleted(object? sender, EventArgs e) => (sender as Entry)?.Focus();

    private void OnContinue(object? sender, EventArgs e)
    {
        var (valid, message, next) = _step switch
        {
            "email" => (s_email.IsMatch(EmailInput.Text ?? ""), "Enter a valid email address", "name"),
            "name" => (
                !string.IsNullOrWhiteSpace(FirstNameInput.Text) && !string.IsNullOrWhiteSpace(LastNameInput.Text),
                "Enter your first and last name",
                "phone"
            ),
            _ => (s_phone.IsMatch(PhoneInput.Text ?? ""), "Enter a 10-digit phone number starting with 0", "done"),
        };
        if (!valid)
        {
            StepError.Text = message;
            StepError.IsVisible = true;
            return;
        }

        StepError.IsVisible = false;
        _step = next;
        EmailStep.IsVisible = next == "email";
        NameStep.IsVisible = next == "name";
        PhoneStep.IsVisible = next == "phone";
        if (next == "done")
        {
            ContinueButton.IsVisible = false;
            DoneStep.IsVisible = true;
            EchoEmail.Text = EmailInput.Text;
            EchoName.Text = $"{FirstNameInput.Text} {LastNameInput.Text}";
            EchoPhone.Text = PhoneInput.Text;
            return;
        }

        FocusStep();
    }

    private void FocusStep() =>
        (
            _step switch
            {
                "email" => EmailInput,
                "name" => FirstNameInput,
                _ => PhoneInput,
            }
        ).Focus();
}
