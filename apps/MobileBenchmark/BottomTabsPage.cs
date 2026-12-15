namespace MobileBenchmark;

/// <summary>
/// The base of the three Bottom Tabs pages. The tab bar is a top-level Shell item, so the example list is not on the navigation
/// stack below it; the system Back button returns to the list explicitly.
/// </summary>
public abstract class BottomTabsPage : ContentPage
{
    protected override bool OnBackButtonPressed()
    {
        _ = Shell.Current.GoToAsync("//ExampleList");
        return true;
    }
}
