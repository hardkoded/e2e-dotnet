// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.WinApp;

public sealed partial class WindowSession
{
    /// <summary>
    /// Reads the app's windows and projects them under the screen root. The main window comes first; every other visible window
    /// of the process (a flyout, a menu, a combo box's list, a tooltip: WinUI puts each in a popup window of its own) follows, in
    /// the same coordinate space, so the model sees the layer that is open. A session before <c>app.open()</c> has no screen to
    /// read, and the step says so.
    /// </summary>
    public Task<Observation> ObserveAsync(CancellationToken cancellationToken) => ObserveAsync(null, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => LocateAsync(expression, timeout, OperationContext.Test, cancellationToken);

    /// <summary>
    /// Resolves a locator against the window as it is now: the reference semantics (<see cref="ExpressionResolution.ResolveExpression"/>)
    /// over the tree the window reports, as upstream's engines over a semantic tree do.
    /// </summary>
    public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(expression);
        var observation = await ObserveAsync(null, context.Screen, cancellationToken).ConfigureAwait(false);
        return [.. ExpressionResolution.ResolveExpression(expression, [.. observation.Roots])];
    }

    /// <summary>
    /// <see cref="ObserveAsync(CancellationToken)"/> with <paramref name="options"/>: with <see cref="ObserveOptions.Pixels"/> the main window's
    /// screenshot is taken with the tree, every secure field painted over. A secure field with no box cannot be covered, so the observation
    /// carries no image and reports no region masked (<see cref="Observation.MaskedRegionCount"/>), and the session withholds it.
    /// </summary>
    public Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => ObserveAsync(options, cancellationToken);

    /// <summary><see cref="ObserveAsync(ObserveOptions?, TimeSpan, CancellationToken)"/> of the window <paramref name="screen"/> names, or of the app's windows when it names none.</summary>
    internal Task<Observation> ObserveAsync(
        ObserveOptions? options,
        string? screen,
        CancellationToken cancellationToken
    ) => ObserveAsync(options, cancellationToken, screen);

    /// <summary>
    /// Whether UI Automation already shows <paramref name="window"/> inside its owner's tree (a dialog shown with an owner): the
    /// observation keeps that copy, so the dialog's controls are not seen twice. A screen still names the window on its own.
    /// </summary>
    private static bool IsNestedInOwner(WindowInfo window, IReadOnlyList<WindowInfo> windows) =>
        window.Owner != 0 && windows.Any(other => other.Handle == window.Owner);

    private async Task<Observation> ObserveAsync(
        ObserveOptions? options,
        CancellationToken cancellationToken,
        string? screen = null
    )
    {
        if (options is { Pixels: true, FullPage: true })
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                "a window observation captures the window; there is no page beyond it to capture"
            );
        }

        var app = _app ?? throw WinAppSupport.InvalidState("no app window is open; call app.open()");
        var windows = await CommandAsync(
                "observe",
                (driver, token) => driver.WindowsAsync(app.ProcessId, token),
                cancellationToken
            )
            .ConfigureAwait(false);
        if (windows.Count == 0)
        {
            throw WinAppSupport.InvalidState(
                $"{app.Name} has no window open; the app may have exited, call app.open()"
            );
        }

        SeeWindows(windows);
        // A call that names a screen reads that window alone, with no popup merged in, and does not move the active window.
        var named = screen is null ? null : ScreenWindow(screen, windows);
        var main = named
            ?? windows.FirstOrDefault(window => window.Handle == _activeWindow)
            ?? windows.FirstOrDefault(window => window.Handle == app.MainWindow)
            ?? Largest(windows)!;
        if (named is null)
        {
            _mainWindow = main.Handle;
        }
        _scale = main.Scale > 0 ? main.Scale : 1;
        var origin = new Point(main.Bounds.X, main.Bounds.Y);
        var viewport = new ViewportSize(main.Bounds.Width / _scale, main.Bounds.Height / _scale);
        _viewport = viewport;

        var focused = await CommandAsync(
                "observe",
                (driver, token) => driver.FocusedAsync(main.Handle, token),
                cancellationToken
            )
            .ConfigureAwait(false);
        var budget = new ProjectionBudget(ObservationLimits.Nodes);
        var roots = new List<SemanticNode>();
        var bindings = new List<NodeBinding>();
        var truncated = false;
        foreach (
            var window in windows
                .Where(window => named is null ? !IsNestedInOwner(window, windows) : window.Handle == named.Handle)
                .OrderBy(window => window.Handle == main.Handle ? 0 : 1)
        )
        {
            var raw = await CommandAsync(
                    "observe",
                    (driver, token) => driver.InspectAsync(window.Handle, token),
                    cancellationToken
                )
                .ConfigureAwait(false);
            var projected = UiaProjection.ProjectWindow(
                raw,
                window.Handle,
                origin,
                _scale,
                focused,
                () => $"n{++_idCounter}",
                budget
            );
            roots.Add(projected.Node);
            truncated |= projected.Truncated;
            bindings.AddRange(
                projected.Index.Select(entry => new NodeBinding(
                    entry.Id,
                    entry.Raw.Handle,
                    entry.WindowHandle,
                    entry.Node,
                    entry.Raw,
                    entry.Role
                ))
            );
            if (budget.Exhausted)
            {
                truncated = true;
                break;
            }
        }

        Remember(bindings);
        Route = WinAppSupport.ScreenLocation(app.Name, main.Title) ?? "";
        EngineScreenshot? pixels = null;
        int? maskedRegionCount = null;
        if (options?.Pixels == true)
        {
            if (HasUnmaskableSecureField())
            {
                maskedRegionCount = 0;
            }
            else
            {
                pixels = await WindowActions.CaptureMaskedAsync(this, cancellationToken).ConfigureAwait(false);
            }
        }

        return new Observation
        {
            Route = Route,
            Pixels = pixels,
            MaskedRegionCount = maskedRegionCount,
            Roots = [UiaProjection.ScreenRoot(roots, viewport)],
            Viewport =
                viewport.Width >= 0.5 && viewport.Height >= 0.5
                    ? new TraceViewport((int)Math.Round(viewport.Width), (int)Math.Round(viewport.Height))
                    : null,
            Truncated = truncated,
            KeyboardVisible = null,
        };
    }

    /// <summary>The newest binding of a secure field, by role and state, for the screenshot mask. Every binding of the last observation is read.</summary>
    internal IReadOnlyList<Rect> SecureRects()
    {
        var latest = Latest;
        return
        [
            .. latest
                .Where(entry => entry.Node.States?.Secure is true && entry.Raw.Bounds is not null)
                .Select(entry => entry.Raw.Bounds!.Value),
        ];
    }

    /// <summary>True when a secure field of the last observation has no box: the mask cannot cover it, so the screenshot is withheld.</summary>
    internal bool HasUnmaskableSecureField() =>
        Latest.Any(entry => entry.Node.States?.Secure is true && entry.Raw.Bounds is null);
}
