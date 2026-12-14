using System.Collections.ObjectModel;

namespace MobileBenchmark;

/// <summary>
/// Upstream's Infinite Scroll List scenario: a paginated list whose next page of 30 items arrives 600 ms after the end is
/// reached, until the target item 137 is on screen to tap.
/// </summary>
public partial class InfiniteScrollList : ContentPage
{
    private const int PageSize = 30;
    private const int TotalItems = 150;
    private const int TargetItem = 137;

    private readonly ObservableCollection<int> _items = [];
    private bool _loading;

    public InfiniteScrollList()
    {
        InitializeComponent();
        Hint.Text = $"Scroll down and tap Item {TargetItem} to complete";
        AppendPage();
        List.ItemsSource = _items;
    }

    /// <summary>Appends one page of deterministic items, so every run produces identical content.</summary>
    private void AppendPage()
    {
        var start = _items.Count;
        for (var item = start + 1; item <= Math.Min(start + PageSize, TotalItems); item++)
        {
            _items.Add(item);
        }
    }

    private async void OnEndReached(object? sender, EventArgs e)
    {
        if (_loading || _items.Count >= TotalItems)
        {
            return;
        }

        _loading = true;
        Loader.IsVisible = true;
        Loader.IsRunning = true;
        await Task.Delay(600);
        AppendPage();
        Loader.IsRunning = false;
        Loader.IsVisible = false;
        _loading = false;
    }

    private void OnItemClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: int item } && item == TargetItem)
        {
            List.IsVisible = false;
            Success.Text = $"Found item {TargetItem}";
            Success.IsVisible = true;
        }
    }
}
