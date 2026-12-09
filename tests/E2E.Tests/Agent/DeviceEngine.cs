// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Agent;

/// <summary>
/// A device with a pinned app, over a document engine: it pins an app, opens no URL, and its <c>restart</c> launches the app, which
/// opens the home route of the world. Upstream's <c>device</c> behavior of <c>createFakeEngine</c>. <see cref="Operations"/> lists the
/// restarts and looks at the screen in the order they reached the engine.
/// </summary>
internal sealed class DeviceEngine
{
    private readonly List<string> _operations = [];

    public DeviceEngine(DocumentWorld world)
    {
        var inner = new ScreenshotEngine(world, _ => ScreenshotEngine.Png());
        Handle = EngineHandleWrap.Wrap(inner.Handle, spec => spec with { Observe = (context, options) =>
                {
                    Record("observe");
                    return spec.Observe!(context, options);
                },
                // A locate resolved over a look, as the session this replaces did.
                Locate = (expression, context) =>
                {
                    Record("observe");
                    return spec.Locate!(expression, context);
                }, Session = spec.Session is { } session
                    ? session with
                    {
                        // A pinned app opens no URL: its restart launches the app (upstream's launchesPinnedApp).
                        Open = null,
                        Restart = async context =>
                        {
                            Record("restart");
                            await session.Open!("/", context).ConfigureAwait(false);
                        },
                    }
                    : null });
    }

    /// <summary>The handle of this engine, over the screenshot document engine's.</summary>
    public EngineHandle Handle { get; }

    public IReadOnlyList<string> Operations
    {
        get
        {
            lock (_operations)
            {
                return [.. _operations];
            }
        }
    }

    private void Record(string operation)
    {
        lock (_operations)
        {
            _operations.Add(operation);
        }
    }
}
