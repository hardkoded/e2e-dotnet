using System.Diagnostics;
using System.Globalization;

namespace MobileBenchmark;

/// <summary>
/// Upstream's Control Inventory scenario: the Fields section's name field, secure passphrase field, key echo field and focus fields (an autofocused field, a second field, a locked one and the focus status), the Toggles section (a switch, a checkbox, a radio group, a disabled and a delayed button, and a hidden text with a visible twin), the Gestures section (a long-press target and a double-tap target that echo the
/// gesture, and the count of taps that arrived with the gap between the last two) and the Device section (the system color scheme, the orientation, the network state, the locale the app launched in,
/// a position read on demand, and the outcome of a biometric prompt).
/// </summary>
public partial class ControlInventory : ContentPage
{
    private const int DelayedButtonMilliseconds = 1500;
    private const int DoubleTapWindowMilliseconds = 300;
    private const int LongPressMilliseconds = 500;
    private const string TokenKey = "benchmark-token";

    private readonly Stopwatch _held = new();
    private long _lastTapTicks = long.MinValue;
    private int _tapCount;
    private bool _delayedArmed;

    public ControlInventory()
    {
        InitializeComponent();
        SwipePadView.Swiped += OnSwiped;
        if (LaunchArgumentsReader.Read() is { } launchArguments)
        {
            LaunchArguments.Text = launchArguments;
            LaunchArguments.IsVisible = true;
        }

        MarkAsTabs(FieldsTab, TogglesTab, GesturesTab, DeviceTab);
        Loaded += (_, _) => Subscribe();
        Unloaded += (_, _) => Unsubscribe();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width > 0 && height > 0)
        {
            Orientation.Text = width > height ? "orientation: landscape" : "orientation: portrait";
        }
    }

    private void OnFieldsTabClicked(object? sender, EventArgs e) => ShowSection(FieldsSection);

    private void OnGesturesTabClicked(object? sender, EventArgs e) => ShowSection(GesturesSection);

    /// <summary>Shows the Toggles section; its delayed button arms itself once, a moment after the section first shows.</summary>
    private async void OnTogglesTabClicked(object? sender, EventArgs e)
    {
        ShowSection(TogglesSection);
        if (_delayedArmed)
        {
            return;
        }

        _delayedArmed = true;
        await Task.Delay(DelayedButtonMilliseconds);
        DelayedButton.IsEnabled = true;
        DelayedStatus.Text = "delayed: ready";
    }

    private void OnWifiToggled(object? sender, ToggledEventArgs e) =>
        WifiStatus.Text = $"wifi: {(e.Value ? "on" : "off")}";

    private void OnNewsletterChanged(object? sender, CheckedChangedEventArgs e) =>
        NewsletterStatus.Text = $"newsletter: {(e.Value ? "on" : "off")}";

    private void OnSizeChanged(object? sender, CheckedChangedEventArgs e)
    {
        if (e.Value && sender is RadioButton { Content: string size })
        {
            SizeStatus.Text = $"size: {size}";
        }
    }

    private void OnDelayedClicked(object? sender, EventArgs e) => DelayedStatus.Text = "delayed: pressed";

    /// <summary>
    /// Gives each section tab the tab role. Upstream's tabs carry <c>accessibilityRole="tab"</c>; MAUI has no such role, so on Android the
    /// button describes itself as a <c>Tab</c> to accessibility services, which is the role description agent-device reads back.
    /// </summary>
    private static void MarkAsTabs(params Button[] tabs)
    {
#if ANDROID
        foreach (var tab in tabs)
        {
            // Loaded, not HandlerChanged: by then MAUI has set its own delegate, which this one must keep.
            tab.Loaded += (sender, _) =>
            {
                if (sender is Button { Handler.PlatformView: Android.Views.View view })
                {
                    var inner = AndroidX.Core.View.ViewCompat.GetAccessibilityDelegate(view);
                    AndroidX.Core.View.ViewCompat.SetAccessibilityDelegate(view, new TabRoleDelegate(inner));
                }
            };
        }
#endif
    }

#if ANDROID
    /// <summary>
    /// Describes the view it is set on as a <c>Tab</c>. It passes the node to <paramref name="inner"/> first, MAUI's delegate,
    /// which gives the node its <c>AutomationId</c> as the resource id.
    /// </summary>
    private sealed class TabRoleDelegate(AndroidX.Core.View.AccessibilityDelegateCompat? inner)
        : AndroidX.Core.View.AccessibilityDelegateCompat
    {
        public override void OnInitializeAccessibilityNodeInfo(
            Android.Views.View? host,
            AndroidX.Core.View.Accessibility.AccessibilityNodeInfoCompat? info
        )
        {
            if (inner is null)
            {
                base.OnInitializeAccessibilityNodeInfo(host!, info!);
            }
            else
            {
                inner.OnInitializeAccessibilityNodeInfo(host!, info!);
            }

            info?.RoleDescription = "Tab";
        }
    }
#endif

    private async void OnDeviceTabClicked(object? sender, EventArgs e)
    {
        ShowSection(DeviceSection);
        ShowNetwork();
        ShowLocale();
        await ShowTokenAsync();
    }

    private async void OnSaveTokenClicked(object? sender, EventArgs e)
    {
        await SecureStorage.Default.SetAsync(TokenKey, "saved");
        await ShowTokenAsync();
    }

    private async Task ShowTokenAsync()
    {
        var token = await SecureStorage.Default.GetAsync(TokenKey);
        TokenStatus.Text = $"token: {token ?? "none"}";
    }

    private void OnNameChanged(object? sender, TextChangedEventArgs e) =>
        NameEcho.Text = string.IsNullOrEmpty(e.NewTextValue) ? "name:" : $"name: {e.NewTextValue}";

    /// <summary>Swaps the plain fields for the focus fields and focuses the first one once it is on screen.</summary>
    private void OnShowFocusFieldsClicked(object? sender, EventArgs e)
    {
        PlainFields.IsVisible = false;
        FocusFields.IsVisible = true;
        Dispatcher.Dispatch(() => AutofocusField.Focus());
    }

    private void OnAutofocusFocused(object? sender, FocusEventArgs e) => FocusStatus.Text = "focus: Autofocus field";

    private void OnSecondFocused(object? sender, FocusEventArgs e) => FocusStatus.Text = "focus: Second field";

    private void OnAutofocusUnfocused(object? sender, FocusEventArgs e) => Blurred("focus: Autofocus field");

    private void OnSecondUnfocused(object? sender, FocusEventArgs e) => Blurred("focus: Second field");

    /// <summary>Clears the focus status only when the field losing focus still owns it, whichever order the platform fires blur and focus in.</summary>
    private void Blurred(string owner)
    {
        if (FocusStatus.Text == owner)
        {
            FocusStatus.Text = "focus: none";
        }
    }

    private void OnPassphraseChanged(object? sender, TextChangedEventArgs e) =>
        PassphraseLength.Text = $"passphrase length: {e.NewTextValue?.Length ?? 0}";

    /// <summary>Echoes the character the soft keyboard typed last; a deletion sends no character, so it leaves the echo as it was.</summary>
    private void OnKeyInputChanged(object? sender, TextChangedEventArgs e)
    {
        if (e.NewTextValue is { Length: > 0 } text && text.Length > (e.OldTextValue?.Length ?? 0))
        {
            KeyStatus.Text = $"key: {text[^1]}";
        }
    }

    private void OnKeyInputCompleted(object? sender, EventArgs e) => KeyStatus.Text = "key: Enter";

    /// <summary>Shows one of the scenario's sections and hides the others.</summary>
    private void ShowSection(View section)
    {
        FieldsSection.IsVisible = section == FieldsSection;
        TogglesSection.IsVisible = section == TogglesSection;
        GesturesSection.IsVisible = section == GesturesSection;
        DeviceSection.IsVisible = section == DeviceSection;
    }

    private void Subscribe()
    {
        ShowColorScheme();
        ShowOrientation();
        Unsubscribe();
        if (Application.Current is { } app)
        {
            app.RequestedThemeChanged += OnThemeChanged;
        }

        DeviceDisplay.Current.MainDisplayInfoChanged += OnDisplayInfoChanged;
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
    }

    private void Unsubscribe()
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeChanged -= OnThemeChanged;
        }

        DeviceDisplay.Current.MainDisplayInfoChanged -= OnDisplayInfoChanged;
        Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
    }

    private void OnThemeChanged(object? sender, AppThemeChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(ShowColorScheme);

    private void OnDisplayInfoChanged(object? sender, DisplayInfoChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(ShowOrientation);

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(ShowNetwork);

    private void ShowColorScheme() =>
        ColorScheme.Text = Application.Current!.RequestedTheme == AppTheme.Dark ? "scheme: dark" : "scheme: light";

    private void ShowOrientation() =>
        Orientation.Text =
            DeviceDisplay.Current.MainDisplayInfo.Orientation == DisplayOrientation.Landscape
                ? "orientation: landscape"
                : "orientation: portrait";

    private void ShowNetwork()
    {
        var connectivity = Connectivity.Current;
        NetworkState.Text =
            connectivity.NetworkAccess == NetworkAccess.Internet || connectivity.NetworkAccess == NetworkAccess.Local
                ? "network: connected"
                : "network: disconnected";
        var profiles = connectivity.ConnectionProfiles;
        NetworkType.Text =
            profiles.Contains(ConnectionProfile.WiFi) ? "network type: wifi"
            : profiles.Contains(ConnectionProfile.Cellular) ? "network type: cellular"
            : "network type: none";
    }

    /// <summary>The locale the app launched in: the region the device had when the process started, which is why a changed locale needs a relaunch.</summary>
    private void ShowLocale() => Locale.Text = $"locale: {CultureInfo.CurrentCulture.Name}";

    /// <summary>A position read on demand: the provider's last fix, or the status the read failed with.</summary>
    private async void OnReadLocationClicked(object? sender, EventArgs e)
    {
        LocationStatus.Text = "location: reading";
        try
        {
            var status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            if (status is not (PermissionStatus.Granted or PermissionStatus.Restricted))
            {
                LocationStatus.Text = "location: permission denied";
                return;
            }

            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(10))
            );
            LocationStatus.Text = location is null
                ? "location: unavailable"
                : string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"location: {location.Latitude:0.0000}, {location.Longitude:0.0000}"
                );
        }
        catch (Exception error)
        {
            LocationStatus.Text = $"location: unavailable ({error.GetType().Name})";
        }
    }

    private async void OnUnlockBiometricsClicked(object? sender, EventArgs e)
    {
        BiometricsStatus.Text = "biometrics: authenticating";
        try
        {
            BiometricsStatus.Text = await Biometrics.AuthenticateAsync()
                ? "biometrics: unlocked"
                : "biometrics: failed";
        }
        catch (Exception)
        {
            BiometricsStatus.Text = "biometrics: failed";
        }
    }

    private void OnHoldMePressed(object? sender, EventArgs e) => _held.Restart();

    private void OnHoldMeReleased(object? sender, EventArgs e) =>
        GestureStatus.Text =
            _held.ElapsedMilliseconds >= LongPressMilliseconds ? "gesture: long press" : "gesture: short press";

    /// <summary>Reports where a tap landed, relative to the pad's top-left corner.</summary>
    private void OnTapPadTapped(object? sender, TappedEventArgs e)
    {
        if (e.GetPosition(TapPad) is { } point)
        {
            PadStatus.Text = $"pad: {FormatPoint(point.X, point.Y)}";
        }
    }

    private void OnSwiped(object? sender, SwipeEventArgs e) =>
        SwipeStatus.Text = $"swipe: {FormatPoint(e.FromX, e.FromY)} to {FormatPoint(e.ToX, e.ToY)}";

    /// <summary>Formats a point relative to a control as the app prints it.</summary>
    private static string FormatPoint(double x, double y) =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{Math.Round(x, MidpointRounding.AwayFromZero)},{Math.Round(y, MidpointRounding.AwayFromZero)}"
        );

    /// <summary>Detects a double tap from consecutive presses and reports the count and the gap, so a pair that missed the window still shows what arrived.</summary>
    private void OnDoubleTapCandidate(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var gap = _tapCount == 0 ? 0 : (int)Stopwatch.GetElapsedTime(_lastTapTicks, now).TotalMilliseconds;
        _lastTapTicks = now;
        _tapCount++;
        TapCount.Text = _tapCount == 1 ? "1 tap" : $"{_tapCount} taps, {gap} ms apart";
        GestureStatus.Text =
            _tapCount > 1 && gap <= DoubleTapWindowMilliseconds ? "gesture: double tap" : "gesture: single tap";
    }
}
