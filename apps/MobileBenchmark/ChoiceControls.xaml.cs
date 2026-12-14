namespace MobileBenchmark;

/// <summary>
/// Upstream's Choice Controls scenario: a size group, a set of checkboxes, a switch and a notes field whose keyboard must
/// be dismissed before the submit button becomes reachable. Success requires the exact combination the instructions describe.
/// </summary>
public partial class ChoiceControls : ContentPage
{
    private bool _keyboardVisible;

    public ChoiceControls()
    {
        InitializeComponent();
    }

    private void OnChoiceChanged(object? sender, CheckedChangedEventArgs e) => Update();

    private void OnRushToggled(object? sender, ToggledEventArgs e) => Update();

    private void OnNotesFocused(object? sender, FocusEventArgs e)
    {
        _keyboardVisible = true;
        Update();
    }

    private void OnNotesUnfocused(object? sender, FocusEventArgs e)
    {
        _keyboardVisible = false;
        Update();
    }

    private void OnPlaceOrder(object? sender, EventArgs e)
    {
        FormSection.IsVisible = false;
        Success.IsVisible = true;
    }

    private bool IsChecked(string id) =>
        FormSection.GetVisualTreeDescendants().OfType<CheckBox>().Single(c => c.AutomationId == id).IsChecked;

    private void Update()
    {
        var medium = FormSection
            .GetVisualTreeDescendants()
            .OfType<RadioButton>()
            .Single(r => r.AutomationId == "size-medium")
            .IsChecked;
        var orderValid =
            medium
            && IsChecked("topping-cheese")
            && IsChecked("topping-olives")
            && !IsChecked("topping-mushrooms")
            && !IsChecked("topping-onions")
            && FormSection.GetVisualTreeDescendants().OfType<Switch>().Single().IsToggled;
        KeyboardWarning.IsVisible = _keyboardVisible;
        PlaceOrder.IsEnabled = orderValid && !_keyboardVisible;
    }
}
