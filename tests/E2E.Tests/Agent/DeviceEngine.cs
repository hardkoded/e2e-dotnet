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
        var inner = new ScreenshotEngine(world, _ => ScreenshotEngine.Png()).Engine;
        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var observe = handle.Observe!;
            var locate = handle.Locate!;
            var navigate = handle.Navigate!;
            Task Restart(EngineCall call)
            {
                Record("restart");
                return navigate(new EngineNavigateOptions("/"), call);
            }

            return handle with
            {
                Observe = (options, call) =>
                {
                    Record("observe");
                    return observe(options, call);
                },
                // A locate resolved over a look, as the session this replaces did.
                Locate = (expression, call) =>
                {
                    Record("observe");
                    return locate(expression, call);
                },
                // A pinned app opens no URL: its open and restart launch the app (upstream's launchesPinnedApp).
                Navigate = null,
                OpenApp = (_, call) => Restart(call),
                Restart = Restart,
            };
        });
    }

    /// <summary>The engine, over the screenshot document engine's.</summary>
    public Engine<object> Engine { get; }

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
