// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>engine/results.ts</c> (<c>handleShapeProblem</c>): what an engine returns, held to the contract at the seam, so a wrong shape fails
/// where the engine produced it, not as a missing member later. .NET-only holder name: C# has no free functions.
/// </summary>
public static class EngineResults
{
    /// <summary>
    /// Why <paramref name="engine"/> is no engine, or null when it is one. Upstream's <c>engineProblem</c> (<c>engine/results.ts</c>), over the
    /// members a C# definition can leave blank or null; the member types upstream checks are the compiler's here.
    /// </summary>
    internal static string? EngineProblem(IEngineDefinition engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (string.IsNullOrWhiteSpace(engine.Name))
        {
            return "engine: name must be a non-empty string";
        }

        var prefix = $"engine \"{engine.Name}\"";
        if (string.IsNullOrWhiteSpace(engine.Version))
        {
            return $"{prefix}: version must be a non-empty string";
        }

        if (string.IsNullOrWhiteSpace(engine.Platform))
        {
            return $"{prefix}: platform must be a non-empty string";
        }

        return engine.AppIdentity is null
            ? $"{prefix}: AppIdentity must be a function that returns the app's default identity"
            : null;
    }

    /// <summary>Whether <paramref name="value"/> is an engine definition with no <see cref="EngineProblem"/>. Upstream's <c>isEngine</c>.</summary>
    internal static bool IsEngine(object? value) => value is IEngineDefinition engine && EngineProblem(engine) is null;

    /// <summary>An ISO-8601 date and time with a zone, as <c>Date.prototype.toISOString</c> and most engines write it. Upstream's <c>ISO_TIME</c>.</summary>
    private static readonly Regex IsoTime = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// What <c>storage.get</c> returned, held to its shape, so a wrong one fails where the engine built it, not in the session store. Upstream's
    /// <c>checkStorage</c>.
    /// </summary>
    /// <exception cref="EngineException"><c>ENGINE_FAILURE</c>: no storage, no data, or an expiry that is not an ISO-8601 time.</exception>
    internal static EngineStorageData CheckStorage(EngineStorageData? value, string engineName)
    {
        EngineException Invalid(string what) =>
            new(EngineErrorCodes.EngineFailure, $"engine {engineName}: storage.get() {what}", retryable: false);
        if (value is null)
        {
            throw Invalid("must return { data, expiresAt? }");
        }

        if (value.Data is null)
        {
            throw Invalid("returned data of type null, not a Blob");
        }

        if (
            value.ExpiresAt is { } expiresAt
            && !(IsoTime.IsMatch(expiresAt) && DateTimeOffset.TryParse(expiresAt, CultureInfo.InvariantCulture, out _))
        )
        {
            throw Invalid("returned an expiresAt that is not an ISO-8601 time");
        }

        return value;
    }

    /// <summary>
    /// An <c>Extend</c> result held to its shape, so a wrong one fails where the engine built it, not as a missing member later. Upstream's
    /// <c>checkExtension</c>.
    /// </summary>
    /// <exception cref="EngineException"><c>ENGINE_FAILURE</c>: the result is not a valid extension.</exception>
    public static EngineExtension CheckExtension(EngineExtension? value, string engineName) =>
        value
        ?? throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"engine {engineName}: extend() must return an extension of {{ Context, Metadata, App, Screen, Keyboard, AgentTools }}"
        );

    /// <summary>
    /// Wraps the steps of each screen and keyboard of <paramref name="extension"/> with <paramref name="wrap"/>; every other member is the
    /// extension's own. Upstream's <c>withScreenSteps</c> (<c>engine/results.ts</c>).
    /// </summary>
    public static EngineExtension WithScreenSteps(
        EngineExtension extension,
        Func<EngineStepFactory, EngineStepFactory> wrap
    )
    {
        ArgumentNullException.ThrowIfNull(extension);
        ArgumentNullException.ThrowIfNull(wrap);
        var screen = extension.Screen;
        var keyboard = extension.Keyboard;
        if (screen is null && keyboard is null)
        {
            return extension;
        }

        return extension with
        {
            Screen = screen is null ? null : (shown, info, step) => screen(shown, info, wrap(step)),
            Keyboard = keyboard is null ? null : (core, info, step) => keyboard(core, info, wrap(step)),
        };
    }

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

        if (UnknownKind(handle.Actions?.Kinds, EngineActionKinds.KnownLocator) is { } unknownAction)
        {
            return $"declares actions.kinds with an unknown kind {DescribeKind(unknownAction.Kind)}";
        }

        if (UnknownKind(handle.PointerActions?.Kinds, EngineActionKinds.Pointer) is { } unknownPointer)
        {
            return $"declares pointerActions.kinds with an unknown kind {DescribeKind(unknownPointer.Kind)}";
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

        if (handle.MeasureViewportIntersection is not null && handle.Locate is null)
        {
            return "declares measureViewportIntersection without locate";
        }

        return null;
    }

    /// <summary>The first entry of <paramref name="declared"/> that is not one of <paramref name="known"/>, boxed so a null entry is still reported. Upstream's <c>unknownKind</c>.</summary>
    private static (string? Kind, bool Found)? UnknownKind(
        IReadOnlyList<string?>? declared,
        IReadOnlyList<string> known
    )
    {
        if (declared is null)
        {
            return null;
        }

        foreach (var kind in declared)
        {
            if (kind is null || !known.Contains(kind))
            {
                return (kind, true);
            }
        }

        return null;
    }

    /// <summary>Formats an invalid action kind for open-time handle diagnostics. Upstream's <c>describeKind</c>.</summary>
    private static string DescribeKind(string? kind) => kind is null ? "of type null" : $"\"{kind}\"";
}
