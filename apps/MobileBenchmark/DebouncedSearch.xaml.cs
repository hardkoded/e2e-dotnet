namespace MobileBenchmark;

/// <summary>Upstream's Debounced Search scenario: a debounced field, then a delayed fetch, then results to select the target from.</summary>
public partial class DebouncedSearch : ContentPage
{
    private const int DebounceMs = 400;
    private const int FetchMs = 800;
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

    private CancellationTokenSource? _search;

    public DebouncedSearch()
    {
        InitializeComponent();
    }

    private static string[] SearchDataset(string query)
    {
        var normalized = query.Trim();
        return normalized.Length == 0
            ? []
            : s_dataset.Where(item => item.Contains(normalized, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private async void OnQueryChanged(object? sender, TextChangedEventArgs e)
    {
        _search?.Cancel();
        _search?.Dispose();
        var source = _search = new CancellationTokenSource();
        var query = e.NewTextValue ?? "";
        try
        {
            await Task.Delay(DebounceMs, source.Token);
            if (query.Trim().Length == 0)
            {
                Show([], query);
                return;
            }

            Results.Clear();
            Empty.IsVisible = false;
            Loading.IsVisible = true;
            await Task.Delay(FetchMs, source.Token);
            Show(SearchDataset(query), query);
        }
        catch (OperationCanceledException)
        {
            // A newer keystroke replaced this search.
            System.Diagnostics.Debug.WriteLine($"search for '{query}' superseded");
        }
    }

    private void Show(string[] items, string query)
    {
        Loading.IsVisible = false;
        Results.Clear();
        foreach (var item in items)
        {
            var row = new Button
            {
                AutomationId = $"result-{item}",
                Text = item,
                BackgroundColor = Colors.Transparent,
                TextColor = Colors.Black,
                HorizontalOptions = LayoutOptions.Start,
            };
            row.Clicked += (_, _) => OnSelected(item);
            Results.Add(row);
        }

        Empty.IsVisible = items.Length == 0 && query.Trim().Length > 0;
    }

    private void OnSelected(string item)
    {
        if (item != Target)
        {
            return;
        }

        SearchSection.IsVisible = false;
        Success.IsVisible = true;
    }
}
