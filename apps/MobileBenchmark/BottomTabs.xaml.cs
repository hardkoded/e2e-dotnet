namespace MobileBenchmark;

/// <summary>Upstream's Bottom Tabs scenario: three tabs, and the action to complete is on the last one.</summary>
public partial class BottomTabs : ContentPage
{
    public BottomTabs()
    {
        InitializeComponent();
    }

    private void OnTab(object? sender, EventArgs e)
    {
        var id = ((Button)sender!).AutomationId;
        HomeTab.IsVisible = id == "tab-home";
        FeedTab.IsVisible = id == "tab-feed";
        ActionsTab.IsVisible = id == "tab-actions";
    }

    private void OnCompleteAction(object? sender, EventArgs e)
    {
        CompleteAction.IsVisible = false;
        Success.IsVisible = true;
    }
}
