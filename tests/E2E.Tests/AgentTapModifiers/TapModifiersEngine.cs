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
    public TapModifiersEngine(Engine<object> inner)
    {
        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var actions = handle.Actions ?? new EngineActions { Kinds = [] };
            var perform = handle.Perform!;
            return handle with
            {
                Actions = actions with
                {
                    Kinds = [.. actions.Kinds.Append("secondaryTap").Distinct(StringComparer.Ordinal)],
                    Modifiers = true,
                },
                Perform = (nodeRef, action, call) =>
                {
                    if (action is LocatorAction.Tap or LocatorAction.DoubleTap or LocatorAction.SecondaryTap)
                    {
                        Clicks.Add(action);
                    }

                    return perform(
                        nodeRef,
                        action is LocatorAction.SecondaryTap secondary
                            ? new LocatorAction.Tap(secondary.Modifiers)
                            : action,
                        call
                    );
                },
            };
        });
    }

    /// <summary>The engine, over the inner engine's.</summary>
    public Engine<object> Engine { get; }

    /// <summary>The taps, double taps, and secondary taps the engine received, in order.</summary>
    public List<LocatorAction> Clicks { get; } = [];
}
