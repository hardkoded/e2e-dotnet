namespace MobileBenchmark;

/// <summary>
/// Upstream's Vision Only scenario: simulates a canvas-rendered app (Flutter, game engines, custom renderers). The whole
/// screen is one <see cref="HiddenStack"/>, which leaves the operating system's accessibility tree, so the agent reads the
/// on-screen instruction and taps the shapes in order from pixels. A wrong tap resets the progress.
/// </summary>
public partial class VisionOnly : ContentPage
{
    private enum Shape
    {
        Circle,
        Square,
        Diamond,
    }

    private static readonly Shape[] Sequence = [Shape.Square, Shape.Circle, Shape.Diamond];

    private int _progress;
    private bool _failed;

    public VisionOnly()
    {
        InitializeComponent();
        Tap(Circle, Shape.Circle);
        Tap(Diamond, Shape.Diamond);
        Tap(Square, Shape.Square);
        Render();
    }

    private void Tap(View view, Shape shape) =>
        view.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => HandleTap(shape)) });

    /// <summary>Advances the sequence when the tapped shape is the next expected one; any wrong tap resets progress and shows an error.</summary>
    private void HandleTap(Shape shape)
    {
        if (shape == Sequence[_progress])
        {
            _failed = false;
            _progress++;
        }
        else
        {
            _failed = true;
            _progress = 0;
        }

        Render();
    }

    private void Render()
    {
        var done = _progress >= Sequence.Length;
        Playing.IsVisible = !done;
        Done.IsVisible = done;
        Progress.Text = $"Progress: {_progress}/{Sequence.Length}{(_failed ? " — wrong shape, start over" : "")}";
    }
}
