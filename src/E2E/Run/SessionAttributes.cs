// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;

namespace E2E;

/// <summary>
/// Starts a test, or every test of a class, from a session a setup test saved. Upstream's <c>session</c> option of <c>test</c> and
/// <c>describe</c>. The session restores before the test body runs; a restore leaves no page open, so the test opens one first. The
/// setup test runs before the test: when the session is not saved yet, the test runs the one setup test of its assembly that declares it
/// (<c>SetupDependencies</c>); a session no setup produced fails the test with
/// <c>SESSION_UNAVAILABLE</c>, and an engine that cannot restore state with <c>UNSUPPORTED_CAPABILITY</c>. The closest attribute wins:
/// the method, then the class, then a base class. A setup test takes only its own method's session. .NET-only name, as the port has no <c>test()</c> options object.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class E2ESessionAttribute(string name) : Attribute
{
    /// <summary>The name a setup test saved the session under.</summary>
    public string Name { get; } =
        string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("session must be the name of a saved session", nameof(name))
            : name;
}

/// <summary>
/// Lists the saved sessions a test starts more contexts from, with <c>context.create({ session })</c>, beside the one of
/// <see cref="E2ESessionAttribute"/>. Upstream's <c>sessions</c> option of <c>test</c> and <c>describe</c>. Each name is one a setup test saves;
/// the setup tests run before the test, as they do for <see cref="E2ESessionAttribute"/>. The closest attribute wins, whole: the method's list
/// replaces the class's, and an empty list on a method names none. A method of a <c>[Serial]</c> class cannot take its own list, which belongs to
/// the group's unit. .NET-only name, as the port has no <c>test()</c> options object.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class E2ESessionsAttribute(params string[] names) : Attribute
{
    /// <summary>The names of the sessions, as the setup tests save them.</summary>
    public IReadOnlyList<string> Names { get; } = names ?? [];
}

/// <summary>
/// What a framework adapter's setup attribute says about a test: it is a setup test, and it saves these sessions (upstream's
/// <c>test.setup(title, { sessions }, fn)</c>). .NET-only: the adapter declares the attribute, because the test framework owns what a
/// test is; <c>E2E.NUnit.E2ESetupAttribute</c> is the NUnit one and <c>E2E.XUnit.V3.E2ESetupAttribute</c> the xUnit v3 one.
/// </summary>
public interface ISessionSetup
{
    /// <summary>The names the setup test saves, each exactly once, with <c>SaveSessionAsync</c>.</summary>
    IReadOnlyList<string> Saves { get; }
}

/// <summary>The session names of a test, read from its method and class.</summary>
internal static class SessionAttributes
{
    private static readonly System.Text.RegularExpressions.Regex SessionName = new(
        @"\A[A-Za-z0-9_.-]{1,128}\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>The session the test restores: the closest <see cref="E2ESessionAttribute"/>, or null.</summary>
    public static string? Restore(Type type, MethodBase? method)
    {
        if (method?.GetCustomAttribute<E2ESessionAttribute>(false) is { } own)
        {
            return own.Name;
        }

        // A setup test starts clean unless it names a session of its own: the class-level session is for the tests that use what setup saved.
        if (method?.GetCustomAttributes(true).OfType<ISessionSetup>().Any() == true)
        {
            return null;
        }

        // The class, its base classes, then the enclosing class with its own bases.
        for (var outer = type; outer is not null; outer = outer.DeclaringType)
        {
            for (var current = outer; current is not null && current != typeof(object); current = current.BaseType)
            {
                if (current.GetCustomAttribute<E2ESessionAttribute>(false) is { } found)
                {
                    return found.Name;
                }
            }
        }

        return null;
    }

    /// <summary>The names the test declares it saves, or null when it is not a setup test.</summary>
    public static IReadOnlyList<string>? Saves(MethodBase? method) =>
        method?.GetCustomAttributes(true).OfType<ISessionSetup>().FirstOrDefault()?.Saves;

    /// <summary>
    /// The saved sessions the test starts more contexts from: the closest <see cref="E2ESessionsAttribute"/>, whole, or none (see
    /// <see cref="TestTargetOptions.Of"/>). Throws <c>COLLECTION_ERROR</c> for a list the registry refuses. Upstream's <c>sessions</c> layer of <c>resolveOptions</c>.
    /// </summary>
    public static IReadOnlyList<string> Sessions(Type type, MethodBase? method, Func<Type, bool>? isSerial = null)
    {
        var options = TestTargetOptions.Of(type, method, isSerial ?? IsSerialByName);
        return options.Error is { } error
            ? throw new ConfigurationException("COLLECTION_ERROR", error)
            : options.Sessions ?? [];
    }

    /// <summary>Why a sessions list is refused at collection, or null. Upstream's <c>validateSessionsOption</c>.</summary>
    internal static string? InvalidSessions(IReadOnlyList<string> names, string label)
    {
        foreach (var name in names)
        {
            if (!SessionName.IsMatch(name ?? string.Empty))
            {
                return $"{label}: every entry of sessions must be the name of a session a setup test saves (1 through 128 ASCII letters, numbers, \"_\", \"-\", or \".\"), got {(name is null ? "null" : "\"" + name + "\"")}";
            }
        }

        return names.Distinct(StringComparer.Ordinal).Count() == names.Count
            ? null
            : $"{label}: sessions lists each name once";
    }

    /// <summary>Every saved session a test starts a context from: its own, then <see cref="Sessions"/>, each once. Upstream's <c>consumedSessions</c>.</summary>
    public static IReadOnlyList<string> Consumed(Type type, MethodBase? method) =>
        [
            .. (Restore(type, method) is { } restored ? [restored] : (IEnumerable<string>)[])
                .Concat(Sessions(type, method))
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>Whether the test consumes a session a setup test produces, by its own attributes or the ones around it. Upstream's <c>consumesSession</c>.</summary>
    public static bool ConsumesSession(Type type, MethodBase? method) => Consumed(type, method).Count > 0;

    // Each adapter declares its own [Serial], all named SerialAttribute.
    private static bool IsSerialByName(Type type) =>
        type.GetCustomAttributes(true)
            .Any(attribute =>
                attribute.GetType() is { Name: "SerialAttribute", Namespace: { } ns }
                && ns.StartsWith("E2E.", StringComparison.Ordinal)
            );
}
