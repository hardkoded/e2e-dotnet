namespace MobileBenchmark;

/// <summary>
/// Upstream's Broken Accessibility scenario: the whole screen is one <see cref="MergedStack"/> (upstream's
/// <c>accessible={true}</c>), nothing inside has an id or a label, and the flow (tap the green circle, type the code, press
/// the arrow) is told only on screen.
/// </summary>
public partial class BrokenAccessibility : ContentPage
{
    private const string SecretCode = "7291";

    public BrokenAccessibility()
    {
        InitializeComponent();
        CodeInstruction.Text = $"Enter the code {SecretCode} and press the arrow";
        Tap(RedCircle, OnWrongShape);
        Tap(GreenSquare, OnWrongShape);
        Tap(BlueCircle, OnWrongShape);
        Tap(GreenCircle, OnRightShape);
        Tap(Arrow, OnArrow);
    }

    private static void Tap(View view, Action action) =>
        view.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(action) });

    private void OnWrongShape() => WrongPick.IsVisible = true;

    private void OnRightShape()
    {
        WrongPick.IsVisible = false;
        PickStep.IsVisible = false;
        CodeStep.IsVisible = true;
    }

    private void OnCodeChanged(object? sender, TextChangedEventArgs e) =>
        Arrow.BackgroundColor = Code.Text == SecretCode ? Color.FromArgb("#2a9d2a") : Color.FromArgb("#aaaaaa");

    private void OnArrow()
    {
        if (Code.Text != SecretCode)
        {
            return;
        }

        CodeStep.IsVisible = false;
        Done.IsVisible = true;
    }
}
