namespace MobileBenchmark;

/// <summary>
/// Upstream's Stack Transitions scenario: two tabs, each pushing a step whose Continue button sits where the previous step had one.
/// The "Steps" tab shows a navigation bar and the "Plain" tab none. Upstream fades between the steps; Shell uses the platform's push.
/// </summary>
public sealed class StackStepOne : BottomTabsPage
{
    public StackStepOne(string prefix)
    {
        Title = "Stack Transitions";
        Shell.SetNavBarIsVisible(this, prefix == "stack");
        Content = StackStep.Layout(
            "Step one",
            new Label
            {
                Text = "Continue pushes step two.",
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
            },
            prefix,
            async () => await Navigation.PushAsync(new StackStepTwo(prefix))
        );
    }

    protected override (string Label, string Id)[] Tabs => [("Steps", "tab-steps"), ("Plain", "tab-plain")];
}

/// <summary>The pushed step. Its Continue completes the flow.</summary>
public sealed class StackStepTwo : ContentPage
{
    public StackStepTwo(string prefix)
    {
        Title = "Step Two";
        Shell.SetNavBarIsVisible(this, prefix == "stack");
        var status = new Label
        {
            Text = "Continue completes the flow.",
            FontSize = 13,
            HorizontalTextAlignment = TextAlignment.Center,
        };
        Content = StackStep.Layout("Step two", status, prefix, () =>
        {
            status.Text = "Step two complete";
            status.AutomationId = "success-message";
        });
    }
}

internal static class StackStep
{
    /// <summary>A title and a line of text above a Continue button held at the bottom, the same place on both steps.</summary>
    public static Grid Layout(string title, Label text, string prefix, Action onContinue)
    {
        var button = new Button { AutomationId = $"{prefix}-continue", Text = "Continue" };
        button.Clicked += (_, _) => onContinue();
        var grid = new Grid
        {
            Padding = 24,
            RowSpacing = 8,
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
            },
        };
        grid.Add(
            new Label
            {
                Text = title,
                FontSize = 20,
                FontAttributes = FontAttributes.Bold,
                HorizontalOptions = LayoutOptions.Center,
            },
            0,
            0
        );
        grid.Add(text, 0, 1);
        grid.Add(button, 0, 3);
        return grid;
    }
}
