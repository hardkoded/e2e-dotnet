namespace MobileBenchmark;

/// <summary>
/// Upstream's Choice Controls scenario: a radio-style size group, checkboxes, a switch, and a notes
/// field whose keyboard must be dismissed before the submit button becomes reachable. Success
/// requires the exact Medium with Cheese and Olives, rush delivery, combination.
/// </summary>
public partial class ChoiceControls : ContentPage
{
    private string? _size;
    private bool _notesFocused;

    public ChoiceControls()
    {
        InitializeComponent();
    }

    private void OnSizeChecked(object? sender, CheckedChangedEventArgs e)
    {
        if (e.Value && sender is RadioButton { Content: string size })
        {
            _size = size;
        }

        UpdateOrder();
    }

    private void OnToppingsChecked(object? sender, CheckedChangedEventArgs e) => UpdateOrder();

    private void OnRushToggled(object? sender, ToggledEventArgs e) => UpdateOrder();

    // MAUI has no cross-platform keyboard-visible event, so the notes field holding focus stands in
    // for upstream's keyboardDidShow: the warning shows and Place order stays disabled until it blurs.
    private void OnNotesFocused(object? sender, FocusEventArgs e)
    {
        _notesFocused = true;
        KeyboardWarning.IsVisible = true;
        UpdateOrder();
    }

    private void OnNotesUnfocused(object? sender, FocusEventArgs e)
    {
        _notesFocused = false;
        KeyboardWarning.IsVisible = false;
        UpdateOrder();
    }

    private void UpdateOrder()
    {
        var toppings = new[]
        {
            CheeseTopping.IsChecked,
            OlivesTopping.IsChecked,
            MushroomsTopping.IsChecked,
            OnionsTopping.IsChecked,
        };
        var orderValid =
            _size == "Medium"
            && toppings.Count(checkedTopping => checkedTopping) == 2
            && CheeseTopping.IsChecked
            && OlivesTopping.IsChecked
            && RushDelivery.IsToggled;
        PlaceOrderButton.IsEnabled = orderValid && !_notesFocused;
    }

    private void OnPlaceOrderClicked(object? sender, EventArgs e)
    {
        FormSection.IsVisible = false;
        Success.IsVisible = true;
    }
}
