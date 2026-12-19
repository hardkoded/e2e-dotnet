namespace MobileBenchmark;

/// <summary>
/// Upstream's Tap After Scroll example: a long virtualized list under a fixed header that shows which row last received
/// a press and how many presses arrived. A tap step can pass while the touch only stops a gliding list (e2e-inc/e2e#3165),
/// so the deterministic suite reads the header to prove that each press reached the app. Not a hard surface.
/// </summary>
public partial class TapAfterScroll : ContentPage
{
    private const int TotalRows = 100;

    private int _presses;

    public TapAfterScroll()
    {
        InitializeComponent();
        List.ItemsSource = Enumerable.Range(1, TotalRows).ToList();
    }

    private void OnRowClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: int row })
        {
            _presses++;
            LastPressed.Text = $"Pressed: row-{row}";
            PressCount.Text = $"Presses: {_presses}";
        }
    }
}
