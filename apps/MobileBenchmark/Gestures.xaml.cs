using System.Diagnostics;

namespace MobileBenchmark;

/// <summary>Upstream's Gestures scenario: a long press, a swipe to the left and a double tap, in sequence.</summary>
public partial class Gestures : ContentPage
{
    private const double SwipeThreshold = -80;
    private const int DoubleTapWindowMilliseconds = 300;
    private const int LongPressMilliseconds = 800;

    private readonly Stopwatch _held = new();
    private int _step;
    private long _lastTapTicks;

    public Gestures()
    {
        InitializeComponent();
        Render();
    }

    /// <summary>Shows the current step's instruction and target, and the success state after the last one.</summary>
    private void Render()
    {
        if (_step == 3)
        {
            StepIndicator.IsVisible = false;
            Instruction.IsVisible = false;
            LongPressTarget.IsVisible = false;
            SwipeTarget.IsVisible = false;
            DoubleTapTarget.IsVisible = false;
            Success.IsVisible = true;
            return;
        }

        StepIndicator.Text = $"Step {_step + 1} of 3";
        Instruction.Text = _step switch
        {
            0 => "Long-press the button below (hold ~1 second)",
            1 => "Swipe the card below to the left",
            _ => "Double-tap the button below",
        };
        LongPressTarget.IsVisible = _step == 0;
        SwipeTarget.IsVisible = _step == 1;
        DoubleTapTarget.IsVisible = _step == 2;
    }

    private void OnHoldPressed(object? sender, EventArgs e) => _held.Restart();

    private void OnHoldReleased(object? sender, EventArgs e)
    {
        if (_step == 0 && _held.ElapsedMilliseconds >= LongPressMilliseconds)
        {
            _step = 1;
            Render();
        }
    }

    private void OnSwiped(object? sender, SwipeEventArgs e)
    {
        if (_step == 1 && e.ToX - e.FromX < SwipeThreshold)
        {
            _step = 2;
            Render();
        }
    }

    /// <summary>Detects a double tap by comparing the timestamps of consecutive presses and advances the flow when two land within the window.</summary>
    private void OnDoubleTapCandidate(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        if (
            _lastTapTicks != 0
            && Stopwatch.GetElapsedTime(_lastTapTicks, now).TotalMilliseconds <= DoubleTapWindowMilliseconds
        )
        {
            if (_step == 2)
            {
                _step = 3;
                Render();
            }
        }

        _lastTapTicks = now;
    }
}
