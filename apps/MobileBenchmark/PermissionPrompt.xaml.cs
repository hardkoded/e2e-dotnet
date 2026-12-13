namespace MobileBenchmark;

/// <summary>
/// Upstream's Permission Prompt scenario: the microphone request, whose OS dialog sits outside the app's accessibility tree,
/// and the recovery path of a denied prompt (system settings, then a re-check).
/// </summary>
public partial class PermissionPrompt : ContentPage
{
    public PermissionPrompt()
    {
        InitializeComponent();
    }

    /// <summary>Requests microphone access, surfacing the OS permission prompt on first run, and records the resulting status.</summary>
    private async void OnRequest(object? sender, EventArgs e)
    {
        Request.IsEnabled = false;
        Request.Text = "Requesting…";
        try
        {
            var status = await Permissions.RequestAsync<Permissions.Microphone>();
            Show(status == PermissionStatus.Granted ? State.Granted : State.Denied);
        }
        finally
        {
            Request.IsEnabled = true;
            Request.Text = "Enable microphone";
        }
    }

    private void OnOpenSettings(object? sender, EventArgs e) => AppInfo.Current.ShowSettingsUI();

    /// <summary>Re-reads the current permission status without prompting, so a grant made in system settings is picked up.</summary>
    private async void OnCheckAgain(object? sender, EventArgs e)
    {
        var status = await Permissions.CheckStatusAsync<Permissions.Microphone>();
        Show(
            status switch
            {
                PermissionStatus.Granted => State.Granted,
                PermissionStatus.Unknown => State.Unknown,
                _ => State.Denied,
            }
        );
    }

    private void Show(State state)
    {
        Granted.IsVisible = state == State.Granted;
        Prompt.IsVisible = state != State.Granted;
        DeniedBanner.IsVisible = state == State.Denied;
        OpenSettings.IsVisible = state == State.Denied;
        CheckAgain.IsVisible = state == State.Denied;
    }

    private enum State
    {
        Unknown,
        Granted,
        Denied,
    }
}
