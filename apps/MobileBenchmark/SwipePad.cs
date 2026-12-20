namespace MobileBenchmark;

/// <summary>Where a swipe started and ended, in device-independent units relative to the pad's top-left corner.</summary>
public sealed class SwipeEventArgs(double fromX, double fromY, double toX, double toY) : EventArgs
{
    public double FromX { get; } = fromX;

    public double FromY { get; } = fromY;

    public double ToX { get; } = toX;

    public double ToY { get; } = toY;
}

/// <summary>
/// Upstream's swipe pad (a View with a PanResponder): reports the start of a touch and the point it lifted at. MAUI's pan
/// gesture does not say where it began, so the platform view's own touch stream is read.
/// </summary>
public sealed class SwipePad : BoxView
{
    public SwipePad()
    {
        Color = Color.FromArgb("#e8f6df");
        CornerRadius = 8;
        HandlerChanged += (_, _) => Attach();
    }

    public event EventHandler<SwipeEventArgs>? Swiped;

    private void Raise(double fromX, double fromY, double toX, double toY) =>
        Swiped?.Invoke(this, new SwipeEventArgs(fromX, fromY, toX, toY));

    private void Attach()
    {
#if ANDROID
        if (Handler?.PlatformView is Android.Views.View view)
        {
            var density = view.Context?.Resources?.DisplayMetrics?.Density ?? 1f;
            var startX = 0.0;
            var startY = 0.0;
            view.Touch += (_, e) =>
            {
                var motion = e.Event;
                if (motion is null)
                {
                    return;
                }

                switch (motion.ActionMasked)
                {
                    case Android.Views.MotionEventActions.Down:
                        startX = motion.GetX() / density;
                        startY = motion.GetY() / density;
                        break;
                    case Android.Views.MotionEventActions.Up:
                        Raise(startX, startY, motion.GetX() / density, motion.GetY() / density);
                        break;
                }

                e.Handled = true;
            };
        }
#elif IOS
        if (Handler?.PlatformView is UIKit.UIView view && view.GestureRecognizers?.Length is null or 0)
        {
            var startX = 0.0;
            var startY = 0.0;
            var pan = new StartAwarePanGestureRecognizer(recognizer =>
            {
                var point = recognizer.LocationInView(view);
                switch (recognizer.State)
                {
                    case UIKit.UIGestureRecognizerState.Began:
                        startX = recognizer.Start.X;
                        startY = recognizer.Start.Y;
                        break;
                    case UIKit.UIGestureRecognizerState.Ended:
                        Raise(startX, startY, point.X, point.Y);
                        break;
                }
            });
            view.AddGestureRecognizer(pan);
        }
#endif
    }

#if IOS
    /// <summary>
    /// A pan recognizer that keeps the point the touch went down at. UIKit only begins a pan after the finger has moved past
    /// its slop, and its translation at that moment does not reliably subtract back to the touch-down point, so the start is
    /// read from the touch itself, as React Native's PanResponder reports it.
    /// </summary>
    private sealed class StartAwarePanGestureRecognizer(Action<StartAwarePanGestureRecognizer> onChanged)
        : UIKit.UIPanGestureRecognizer(recognizer => onChanged((StartAwarePanGestureRecognizer)recognizer))
    {
        public CoreGraphics.CGPoint Start { get; private set; }

        public override void TouchesBegan(Foundation.NSSet touches, UIKit.UIEvent evt)
        {
            if (touches.AnyObject is UIKit.UITouch touch && View is { } view)
            {
                Start = touch.LocationInView(view);
            }

            base.TouchesBegan(touches, evt);
        }
    }
#endif
}
