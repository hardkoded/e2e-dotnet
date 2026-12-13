using System.Diagnostics;

namespace MobileBenchmark;

/// <summary>
/// Upstream's Gestures scenario: long-press, swipe left, and double-tap targets in sequence, so the
/// flow only completes when all three gestures land.
/// </summary>
public partial class Gestures : ContentPage
{
    private const double SwipeThreshold = -80;
    private const int DoubleTapWindowMilliseconds = 300;
    private const int LongPressMilliseconds = 500;

    private readonly Stopwatch _held = new();
    private int _step;
    private long _lastTapTicks = long.MinValue;
    private double _swipeX;

    public Gestures()
    {
        InitializeComponent();
    }

    private void OnLongPressPressed(object? sender, EventArgs e) => _held.Restart();

    private void OnLongPressReleased(object? sender, EventArgs e)
    {
        if (_step == 0 && _held.ElapsedMilliseconds >= LongPressMilliseconds)
        {
            ShowStep(1);
        }
    }

    // MAUI 11 reports Completed without translation, so the displacement is read from the Running
    // events and judged when the gesture completes.
    private void OnSwipePanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        if (e.StatusType == GestureStatus.Running)
        {
            _swipeX = e.TotalX;
        }
        else if (e.StatusType == GestureStatus.Completed)
        {
            if (_step == 1 && _swipeX < SwipeThreshold)
            {
                ShowStep(2);
            }

            _swipeX = 0;
        }
        else if (e.StatusType == GestureStatus.Canceled)
        {
            _swipeX = 0;
        }
    }

    /// <summary>Detects a double tap by comparing timestamps of consecutive presses, as upstream's candidate handler does.</summary>
    private void OnDoubleTapCandidate(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var withinWindow =
            _lastTapTicks != long.MinValue
            && Stopwatch.GetElapsedTime(_lastTapTicks, now).TotalMilliseconds <= DoubleTapWindowMilliseconds;
        _lastTapTicks = now;
        if (_step == 2 && withinWindow)
        {
            ShowStep(3);
        }
    }

    private void ShowStep(int step)
    {
        _step = step;
        StepIndicator.Text = $"Step {Math.Min(step + 1, 3)} of 3";
        LongPressStep.IsVisible = step == 0;
        SwipeStep.IsVisible = step == 1;
        DoubleTapStep.IsVisible = step == 2;
        if (step >= 3)
        {
            FlowSection.IsVisible = false;
            Success.IsVisible = true;
        }
    }
}
