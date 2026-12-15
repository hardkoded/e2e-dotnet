namespace MobileBenchmark;

/// <summary>The last tab of upstream's Bottom Tabs scenario, where the action to complete is.</summary>
public partial class BottomTabsActions : BottomTabsPage
{
    public BottomTabsActions()
    {
        InitializeComponent();
    }

    private void OnCompleteAction(object? sender, EventArgs e)
    {
        CompleteAction.IsVisible = false;
        Success.IsVisible = true;
    }
}
