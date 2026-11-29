namespace MobileBenchmark;

/// <summary>
/// Upstream's Huge Virtualized List scenario: all 600 rows exist up front, but the list only materializes the rows near the
/// viewport, so off-screen rows never appear in the accessibility tree.
/// </summary>
public partial class HugeVirtualizedList : ContentPage
{
    private const int TotalRows = 600;
    private const int TargetRow = 512;

    public HugeVirtualizedList()
    {
        InitializeComponent();
        Hint.Text = $"All {TotalRows} rows are loaded. Scroll to {RowLabel(TargetRow)} and tap it.";
        List.ItemsSource = Enumerable.Range(1, TotalRows).ToList();
    }

    /// <summary>Formats a row number with leading zeros ("Row 0007", "Row 0512").</summary>
    private static string RowLabel(int row) => $"Row {row:D4}";

    private void OnRowClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: int row } && row == TargetRow)
        {
            List.IsVisible = false;
            Success.Text = $"Found {RowLabel(TargetRow)}";
            Success.IsVisible = true;
        }
    }
}
