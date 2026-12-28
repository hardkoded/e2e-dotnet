// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;

namespace E2E.Internal;

/// <summary>Upstream's <c>internal/options.ts</c>: the checks of an options object a call takes.</summary>
internal static class Options
{
    /// <summary>
    /// Whether <paramref name="options"/> sets a member beyond <see cref="ActionOptions"/> (whose <c>Timeout</c> core spends), the engine-specific
    /// part core forwards.
    /// </summary>
    internal static bool HasEngineMembers(ActionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var known = typeof(ActionOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .ToHashSet();
        return options
            .GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Any(property => !known.Contains(property.Name) && property.GetValue(options) is not null);
    }

    /// <summary>
    /// The engine-specific part of <paramref name="options"/>: a copy with <see cref="ActionOptions.Timeout"/> cleared, which core spends, or null
    /// when no member beyond the timeout is set. Upstream destructures <c>timeout</c> out of the options and forwards the rest.
    /// </summary>
    internal static ActionOptions? WithoutTimeout(ActionOptions options)
    {
        if (!HasEngineMembers(options))
        {
            return null;
        }

        var copy = (ActionOptions)MemberwiseCloneMethod.Invoke(options, null)!;
        typeof(ActionOptions).GetProperty(nameof(ActionOptions.Timeout))!.SetValue(copy, null);
        return copy;
    }

    /// <summary>
    /// The engine-specific part of <paramref name="options"/>: a copy with <see cref="AppOpenOptions.Timeout"/> cleared, which core spends, or
    /// null when there are no options. Upstream destructures <c>timeout</c> out of <c>app.open()</c>'s options and forwards the rest.
    /// </summary>
    internal static AppOpenOptions? WithoutTimeout(AppOpenOptions? options)
    {
        if (options is null || options.Timeout is null)
        {
            return options;
        }

        var copy = (AppOpenOptions)MemberwiseCloneMethod.Invoke(options, null)!;
        typeof(AppOpenOptions).GetProperty(nameof(AppOpenOptions.Timeout))!.SetValue(copy, null);
        return copy;
    }

    private static readonly MethodInfo MemberwiseCloneMethod = typeof(object).GetMethod(
        "MemberwiseClone",
        BindingFlags.Instance | BindingFlags.NonPublic
    )!;

    /// <summary>
    /// Refuses an options object that carries a member beyond the ones <paramref name="allowed"/> declares, as upstream's
    /// <c>rejectUnknownOptions</c> refuses an unknown key. A typed options object has no unknown keys of its own, so a subclass of
    /// <paramref name="allowed"/> is the "unknown key": an engine that takes options validates its own type, and one that takes none calls this.
    /// Throws <c>INVALID_ARGUMENT</c> naming the first member the engine does not take. Null passes.
    /// </summary>
    /// <param name="api">The call the options belong to, as the message names it.</param>
    /// <param name="options">The options object, or null.</param>
    /// <param name="allowed">The options type the call takes; <see cref="ActionOptions"/> (the timeout core strips) by default.</param>
    internal static void RejectUnknownOptions(string api, object? options, Type? allowed = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(api);
        if (options is null)
        {
            return;
        }

        allowed ??= typeof(ActionOptions);
        if (UnknownMember(options, allowed) is { } name)
        {
            throw new TestException("INVALID_ARGUMENT", $"{api}() has unknown option \"{name}\"");
        }
    }

    /// <summary>
    /// Upstream's <c>rejectUnknownKeys</c> with <c>INVALID_ARGUMENT</c>, whose message names <paramref name="label"/>, the key, and the nearest
    /// of <paramref name="keys"/> or all of them. The unknown key of a typed object is a member <paramref name="allowed"/> does not declare.
    /// </summary>
    internal static void RejectUnknownKeys(string label, object? value, Type allowed, IReadOnlyList<string> keys)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        ArgumentNullException.ThrowIfNull(allowed);
        ArgumentNullException.ThrowIfNull(keys);
        if (value is null || UnknownMember(value, allowed) is not { } key)
        {
            return;
        }

        var hint = Suggestions.DidYouMean(key, keys);
        throw new TestException(
            "INVALID_ARGUMENT",
            $"{label} has unknown key \"{key}\"{(hint.Length == 0 ? "; expected one of " + string.Join(", ", keys) : hint)}"
        );
    }

    /// <summary>The first member set on <paramref name="options"/> that <paramref name="allowed"/> does not declare, in camel case, or null.</summary>
    private static string? UnknownMember(object options, Type allowed)
    {
        if (options.GetType() == allowed)
        {
            return null;
        }

        var known = allowed
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extra = options
            .GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(property => !known.Contains(property.Name) && property.GetValue(options) is not null);
        return extra is null ? null : char.ToLowerInvariant(extra.Name[0]) + extra.Name[1..];
    }
}
