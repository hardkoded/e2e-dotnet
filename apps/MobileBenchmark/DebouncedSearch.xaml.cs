namespace MobileBenchmark;

/// <summary>
/// Upstream's Debounced Search scenario: typing waits out a debounce, then a simulated fetch, before
/// the filtered results land; selecting the target completes the scenario.
/// </summary>
public partial class DebouncedSearch : ContentPage
{
    private const int DebounceMilliseconds = 400;
    private const int FetchMilliseconds = 800;
    private const string Target = "Benchmark Target";

    private static readonly string[] s_dataset =
    [
        "Alpha Report",
        "Benchmark Target",
        "Benchmark Baseline",
        "Beta Rollout",
        "Bench Press Guide",
        "Charlie Checklist",
        "Delta Dashboard",
        "Echo Environment",
    ];

    private CancellationTokenSource? _debounce;

    public DebouncedSearch()
    {
        InitializeComponent();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        _debounce?.Cancel();
        _debounce = new CancellationTokenSource();
        _ = SearchAsync(_debounce.Token);
    }

    private async Task SearchAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(DebounceMilliseconds, token);
            var query = SearchInput.Text ?? "";
            if (string.IsNullOrWhiteSpace(query))
            {
                ShowResults([]);
                Loader.IsVisible = false;
                return;
            }

            Loader.IsVisible = true;
            await Task.Delay(FetchMilliseconds, token);
            Loader.IsVisible = false;
            ShowResults(SearchDataset(query));
        }
        catch (OperationCanceledException)
        {
            // A newer keystroke superseded this search.
        }
    }

    /// <summary>Filters the deterministic dataset with a case-insensitive substring match, as upstream's search endpoint does.</summary>
    private static string[] SearchDataset(string query)
    {
        var normalized = query.Trim().ToLowerInvariant();
        return s_dataset.Where(item => item.ToLowerInvariant().Contains(normalized)).ToArray();
    }

    private void ShowResults(string[] results)
    {
        Results.Children.Clear();
        Empty.IsVisible = results.Length == 0 && !string.IsNullOrWhiteSpace(SearchInput.Text);
        foreach (var item in results)
        {
            var row = new Button
            {
                AutomationId = $"result-{item}",
                Text = item,
                BindingContext = item,
                HorizontalOptions = LayoutOptions.Fill,
                BackgroundColor = Colors.Transparent,
                TextColor = Colors.Black,
                Clicked = OnResultClicked,
            };
            Results.Children.Add(row);
        }
    }

    private void OnResultClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: string item } && item == Target)
        {
            SearchSection.IsVisible = false;
            Success.IsVisible = true;
        }
    }
}
