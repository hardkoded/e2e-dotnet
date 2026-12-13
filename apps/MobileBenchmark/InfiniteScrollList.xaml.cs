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

    private bool _loading;
    private int _loaded;

    public InfiniteScrollList()
    {
        InitializeComponent();
        AppendPage();
    }

    private void AppendPage()
    {
        var start = _loaded;
        var count = Math.Min(PageSize, TotalItems - start);
        for (var i = 1; i <= count; i++)
        {
            var item = start + i;
            var row = new Button
            {
                AutomationId = $"item-{item}",
                Text = $"Item {item}",
                BindingContext = item,
                HorizontalOptions = LayoutOptions.Fill,
                BackgroundColor = Colors.Transparent,
                TextColor = Colors.Black,
                Clicked = OnItemClicked,
            };
            Items.Children.Add(row);
        }

        _loaded += count;
    }

    private void OnItemClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: int item } && item == TargetItem)
        {
            ListScroll.IsVisible = false;
            Success.IsVisible = true;
        }
    }

    private async void OnListScrolled(object? sender, ScrolledEventArgs e)
    {
        var remaining = e.ContentSize.Height - e.ViewportSize.Height - e.ScrollY;
        if (!_loading && _loaded < TotalItems && remaining < e.ViewportSize.Height)
        {
            _loading = true;
            Loader.IsVisible = true;
            await Task.Delay(LoadDelayMilliseconds);
            AppendPage();
            Loader.IsVisible = false;
            _loading = false;
        }
    }
}
