using System.Collections.ObjectModel;

namespace MobileBenchmark;

/// <summary>
/// Upstream's Infinite Scroll List scenario: a paginated list that loads the next page as the end is
/// approached, so the target item is several pages down and only the loaded rows are in the tree.
/// </summary>
public partial class InfiniteScrollList : ContentPage
{
    private const int PageSize = 30;
    private const int TotalItems = 150;
    private const int TargetItem = 137;
    private const int LoadDelayMilliseconds = 600;

    private readonly ObservableCollection<int> _items = [];
    private bool _loading;

    public InfiniteScrollList()
    {
        InitializeComponent();
        List.ItemsSource = _items;
        AppendPage();
    }

    private void AppendPage()
    {
        var start = _items.Count;
        var count = Math.Min(PageSize, TotalItems - start);
        for (var i = 1; i <= count; i++)
        {
            _items.Add(start + i);
        }
    }

    private void OnItemClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: int item } && item == TargetItem)
        {
            List.IsVisible = false;
            Success.IsVisible = true;
        }
    }

    private async void OnRemainingItemsReached(object? sender, EventArgs e)
    {
        if (_loading || _items.Count >= TotalItems)
        {
            return;
        }

        _loading = true;
        Loader.IsVisible = true;
        await Task.Delay(LoadDelayMilliseconds);
        AppendPage();
        Loader.IsVisible = false;
        _loading = false;
    }
}
