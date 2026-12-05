// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// .NET-only (#2790): reads an <see cref="EngineHandle"/> as the <see cref="EngineCapabilities"/> flags the port's harness still reports and
/// branches on (the report's target provenance, a pinned app, the video plan). Upstream reads the handle's own members at each of those places;
/// the flags go away with <see cref="IEngine"/> (#2341).
/// </summary>
internal static class EngineHandleCapabilities
{
    /// <summary>The flags <paramref name="engine"/> declares.</summary>
    public static EngineCapabilities Of(EngineHandle engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        var flags = EngineCapabilities.None;
        var actions = engine.Actions ?? [];
        var session = engine.Session;
        Add(ref flags, engine.Observe is not null, EngineCapabilities.Observation);
        Add(ref flags, engine.Perform is not null, EngineCapabilities.Actions);
        Add(ref flags, engine.Locate is not null, EngineCapabilities.Location);
        Add(ref flags, engine.Keyboard is not null, EngineCapabilities.Keyboard);
        Add(ref flags, actions.Contains("swipe") || actions.Contains("scrollIntoView"), EngineCapabilities.Scroll);
        Add(ref flags, session?.Back is not null, EngineCapabilities.History);
        Add(ref flags, engine.Artifacts?.Screenshot is not null, EngineCapabilities.Screenshot);
        Add(ref flags, engine.TapModifiers == true, EngineCapabilities.TapModifiers);
        Add(ref flags, engine.Artifacts?.StartVideo is not null, EngineCapabilities.Video);

        // Upstream's launchesPinnedApp: a session with a restart and no open.
        Add(ref flags, session is { Restart: not null, Open: null }, EngineCapabilities.PinnedApp);
        Add(ref flags, actions.Contains("setInputFiles"), EngineCapabilities.Upload);
        Add(ref flags, engine.State is not null, EngineCapabilities.State);
        Add(ref flags, session?.Resize is not null, EngineCapabilities.Resize);
        Add(ref flags, session?.SwitchTab is not null, EngineCapabilities.SwitchTab);
        Add(ref flags, session?.CloseTab is not null, EngineCapabilities.CloseTab);
        Add(ref flags, engine.ReadStyle is not null, EngineCapabilities.ComputedStyle);
        Add(ref flags, session?.OpenLink is not null, EngineCapabilities.OpenLink);
        Add(ref flags, engine.ViewportIntersection is not null, EngineCapabilities.ViewportIntersection);
        return flags;
    }

    private static void Add(ref EngineCapabilities flags, bool declared, EngineCapabilities flag)
    {
        if (declared)
        {
            flags |= flag;
        }
    }
}
