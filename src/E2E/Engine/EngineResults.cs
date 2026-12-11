// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>engine/results.ts</c> (<c>handleShapeProblem</c>): what an engine returns, held to the contract at the seam, so a wrong shape fails
/// where the engine produced it, not as a missing member later. .NET-only holder name: C# has no free functions.
/// </summary>
public static class EngineResults
{
    /// <summary>
    /// What is wrong with the members an opened handle declares, or null: a member that comes with another (<c>perform</c> with <c>actions</c>,
    /// <c>performAt</c> with <c>pointerActions</c>, video's start with its stop) and a group missing a required method. Read once at open, so a
    /// half-declared capability fails there and not at its first use. Upstream's <c>handleShapeProblem</c>.
    /// </summary>
    public static string? HandleShapeProblem(EngineSessionHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        (bool One, bool Other, string Rule)[] pairs =
        [
            (handle.Perform is not null, handle.Actions is not null, "declare perform and actions together"),
            (
                handle.PerformAt is not null,
                handle.PointerActions is not null,
                "declare performAt and pointerActions together"
            ),
            (
                handle.Artifacts?.StartVideo is not null,
                handle.Artifacts?.StopVideo is not null,
                "declare artifacts.startVideo and stopVideo together"
            ),
        ];
        foreach (var (one, other, rule) in pairs)
        {
            if (one != other)
            {
                return $"must {rule}";
            }
        }

        if (handle.Perform is not null && handle.Actions is not { Kinds.Count: > 0 })
        {
            return "must give perform with a non-empty actions.kinds";
        }

        if (handle.PerformAt is not null && handle.PointerActions is not { Kinds.Count: > 0 })
        {
            return "must give performAt with a non-empty pointerActions.kinds";
        }

        (string Name, object? Group, (string Method, bool Present)[] Required)[] groups =
        [
            (
                "keyboard",
                handle.Keyboard,
                [("type", handle.Keyboard?.Type is not null), ("press", handle.Keyboard?.Press is not null)]
            ),
            (
                "screens",
                handle.Screens,
                [
                    ("list", handle.Screens?.List is not null),
                    ("focus", handle.Screens?.Focus is not null),
                    ("close", handle.Screens?.Close is not null),
                ]
            ),
            (
                "storage",
                handle.Storage,
                [("get", handle.Storage?.Get is not null), ("set", handle.Storage?.Set is not null)]
            ),
            ("artifacts", handle.Artifacts, [("screenshot", handle.Artifacts?.Screenshot is not null)]),
        ];
        foreach (var (name, group, required) in groups)
        {
            if (group is null)
            {
                continue;
            }

            foreach (var (method, present) in required)
            {
                if (!present)
                {
                    return $"declares {name} without {name}.{method}()";
                }
            }
        }

        if (handle.Screens is not null && handle.Observe is null)
        {
            return "declares screens without observe";
        }

        return null;
    }
}
