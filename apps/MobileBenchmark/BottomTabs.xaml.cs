namespace MobileBenchmark;

/// <summary>Upstream's Bottom Tabs scenario: navigate between tabs and complete an action on the last tab.</summary>
public partial class BottomTabs : ContentPage
{
    public BottomTabs()
    {
        InitializeComponent();
    }

    private void OnHomeTabClicked(object? sender, EventArgs e) => ShowTab(HomeTab);

    private void OnFeedTabClicked(object? sender, EventArgs e) => ShowTab(FeedTab);

    private void OnActionsTabClicked(object? sender, EventArgs e) => ShowTab(ActionsTab);

    private void OnCompleteActionClicked(object? sender, EventArgs e)
    {
        CompleteActionButton.IsVisible = false;
        Success.IsVisible = true;
    }

    /// <summary>Shows one tab's content and hides the others.</summary>
    private void ShowTab(View tab)
    {
        HomeTab.IsVisible = tab == HomeTab;
        FeedTab.IsVisible = tab == FeedTab;
        ActionsTab.IsVisible = tab == ActionsTab;
    }
}
