// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentTapModifiers;

/// <summary>
/// An engine over another that declares <see cref="EngineCapabilities.TapModifiers"/> and keeps every tap, double tap, and secondary tap it
/// is sent. The inner document engine has no secondary button, so a secondary tap reaches it as the tap it stands in for.
/// </summary>
internal sealed class TapModifiersEngine
{
    public TapModifiersEngine(IEngine inner)
    {
        var innerHandle = E2E.Engine.EngineHandleAdapter.ToHandle(inner);
        Handle = EngineHandleWrap.Wrap(innerHandle, spec =>
            spec with
            {
                TapModifiers = true,
                Actions = [.. (innerHandle.Actions ?? []).Append("secondaryTap").Distinct(StringComparer.Ordinal)],
                Perform = (nodeRef, action, context) =>
                {
                    if (action is LocatorAction.Tap or LocatorAction.DoubleTap or LocatorAction.SecondaryTap)
                    {
                        Clicks.Add(action);
                    }

                    return innerHandle.Perform!(
                        nodeRef,
                        action is LocatorAction.SecondaryTap secondary
                            ? new LocatorAction.Tap(secondary.Modifiers)
                            : action,
                        context
                    );
                },
            }
        );
    }

    /// <summary>The handle of this engine, over the inner engine's.</summary>
    public EngineHandle Handle { get; }

    /// <summary>The taps, double taps, and secondary taps the engine received, in order.</summary>
    public List<LocatorAction> Clicks { get; } = [];
}
