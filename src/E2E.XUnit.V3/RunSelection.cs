// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace E2E.XUnit.V3;

/// <summary>
/// The tests the test filters left out of this run, and how an assembly's tests are found for them (.NET-only: upstream's host applies
/// <c>filterSelection</c> to the collected files; xUnit has no collection step the fixture can ask, so the tests are found by reflection).
/// The selection is made once, by <see cref="E2ERunFixture"/>, and each <see cref="E2ETest"/> skips itself at its start.
/// </summary>
internal static class RunSelection
{
    /// <summary>The trait key that names a category, as <c>dotnet test --filter "TestCategory=..."</c> reads it.</summary>
    internal const string CategoryTrait = "TestCategory";

    // The contract of xUnit v3 for an exception that skips a test: its message starts with this, and the rest is the reason.
    internal const string DynamicSkipToken = "$XunitDynamicSkip$";

    private static IReadOnlyDictionary<string, string> _excluded = new Dictionary<string, string>(
        StringComparer.Ordinal
    );

    private static IReadOnlyDictionary<string, double> _relevance = new Dictionary<string, double>(
        StringComparer.Ordinal
    );

    private static readonly Lock Gate = new();

    /// <summary>Keeps the scores the test filters gave the tests of this run, by test key, for the orderers that start the likeliest tests first.</summary>
    public static void SetRelevance(IReadOnlyDictionary<string, double> relevance) =>
        Volatile.Write(ref _relevance, relevance);

    /// <summary>How likely the test filters rated a test to fail on this change, from 0 to 1; 0 for a test none scored.</summary>
    public static double RelevanceOf(Type fixture, string? method) =>
        method is not null && Volatile.Read(ref _relevance).TryGetValue(KeyOf(fixture, method), out var score)
            ? score
            : 0;

    /// <summary>The relevance band (upstream's <c>relevanceBand</c>) of the best-scored test of a class.</summary>
    internal static int BandOfClass(string className)
    {
        var best = 0;
        foreach (var (key, score) in Volatile.Read(ref _relevance))
        {
            if (key.StartsWith(className + ".", StringComparison.Ordinal))
            {
                best = Math.Max(best, Units.RelevanceBand(score));
            }
        }

        return best;
    }

    public static void Set(IReadOnlyDictionary<string, string> excluded) => Volatile.Write(ref _excluded, excluded);

    /// <summary>Adds what one run fixture left out to what the others did, so a second assembly fixture never lifts an exclusion.</summary>
    public static void Add(IReadOnlyDictionary<string, string> excluded)
    {
        lock (Gate)
        {
            _excluded = new Dictionary<string, string>(_excluded, StringComparer.Ordinal)
                .Concat(excluded)
                .GroupBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Value, StringComparer.Ordinal);
        }
    }

    /// <summary>Ends a test the filters left out as skipped, with their reason, before its session starts.</summary>
    public static void SkipIfLeftOut(Type fixture, string? method, Func<string> target)
    {
        if (
            method is not null
            && HostTestFilters.ReasonFor(Volatile.Read(ref _excluded), KeyOf(fixture, method), target) is { } reason
        )
        {
            throw new InvalidOperationException(DynamicSkipToken + reason);
        }
    }

    /// <summary>Ends the test as skipped, with <paramref name="reason"/>, before its session starts.</summary>
    public static void SkipWith(string reason) => throw new InvalidOperationException(DynamicSkipToken + reason);

    /// <summary>Ends a setup test as skipped when it already ran for a test that restores its session (see <c>SetupDependencies</c>).</summary>
    public static void SkipIfSetupRan(Type fixture, string? method)
    {
        if (SetupDependencies.HasRun(fixture, method))
        {
            throw new InvalidOperationException(
                DynamicSkipToken + "the setup test already ran for a test that restores its session"
            );
        }
    }

    /// <summary>The line of the test's <c>[Fact]</c> or <c>[Theory]</c>, which the compiler told the attribute.</summary>
    internal static E2E.Internal.SourceLocation? SourceOf(MethodBase? method) =>
        method?.GetCustomAttributes(true).OfType<IFactAttribute>().FirstOrDefault() is { } fact
            ? E2E.Internal.Source.Declared(fact.SourceFilePath, fact.SourceLineNumber ?? 0)
            : null;

    private static string KeyOf(Type fixture, string method) => E2EFixture.TestFileOf(fixture) + "." + method;

    /// <summary>The tests of <paramref name="assembly"/>: every method of a concrete <see cref="E2ETest"/> that xUnit runs, a theory once.</summary>
    public static IReadOnlyList<DiscoveredTest> Discover(Assembly assembly) =>
        Discover(LoadableTypes(assembly), assembly);

    /// <summary>The tests of <paramref name="types"/>, whose assembly's traits they carry.</summary>
    internal static IReadOnlyList<DiscoveredTest> Discover(
        IEnumerable<Type> types,
        Assembly assembly,
        bool includeExplicit = false
    )
    {
        var found = new List<DiscoveredTest>();
        foreach (
            var type in types
                .Where(type => type is { IsAbstract: false, IsClass: true } && typeof(E2ETest).IsAssignableFrom(type))
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
        )
        {
            var typeTags = TagsOf(type, assembly).ToList();
            foreach (
                var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .OrderBy(method => method.MetadataToken)
            )
            {
                var fact = method.GetCustomAttributes(true).OfType<IFactAttribute>().FirstOrDefault();
                if (fact is null || (!includeExplicit && fact.Explicit == true))
                {
                    continue;
                }

                found.Add(
                    new DiscoveredTest(
                        KeyOf(type, method.Name),
                        type.Namespace ?? "",
                        TypeNameOf(type),
                        method.Name,
                        [.. typeTags, .. CategoriesOf(method)],
                            // A skip with a condition (SkipUnless, SkipWhen) is decided when the test runs, so it is not an outright skip.
                            method.GetCustomAttribute<FixmeAttribute>(true)
                                is { } fixme
                                ? E2E.Internal.Skip.FixmeReason(fixme.Reason)
                            : string.IsNullOrEmpty(fact.Skip)
                            || fact.SkipUnless is not null
                            || fact.SkipWhen is not null
                                ? null
                            : fact.Skip,
                        method.IsDefined(typeof(FixmeAttribute), true),
                        OnlyMarkers: HostTestFilters.OnlyMarkers(
                            type,
                            method,
                            typeof(OnlyAttribute),
                            KeyOf(type, method.Name)
                        ),
                        Scope: TestTargetOptions.Of(type, method, around =>
                            around.IsDefined(typeof(SerialAttribute), true)
                        ),
                        Saves: SessionAttributes.Saves(method),
                        Session: SessionAttributes.Restore(type, method),
                        Fixture: type,
                        Method: method,
                        Constructions: () => ConstructionsOf(type),
                        Source: E2E.Internal.Source.Declared(fact.SourceFilePath, fact.SourceLineNumber ?? 0)
                    )
                );
            }
        }

        return found;
    }

    // xUnit passes a constructor its fixtures (class, collection, assembly) and its own helpers, or a parameter's default. Planning passes
    // null for a fixture, so no fixture code of the user's runs a second time; a target read from a fixture then fails or is only an estimate.
    private static IEnumerable<FixtureConstruction> ConstructionsOf(Type type)
    {
        if (type.GetConstructors() is not [var constructor])
        {
            return [];
        }

        var parameters = constructor.GetParameters();
        return
        [
            new(
                type,
                [.. parameters.Select(parameter => parameter.HasDefaultValue ? parameter.DefaultValue : null)],
                // A fixture is a class, and xUnit injects one even where the parameter has a default. Its helpers, such as ITestOutputHelper,
                // are interfaces, and choose no target.
                parameters.Any(parameter =>
                    !parameter.ParameterType.IsInterface
                    && (
                        !parameter.HasDefaultValue
                        || (parameter.ParameterType.IsClass && parameter.ParameterType != typeof(string))
                    )
                )
            ),
        ];
    }

    // A type that fails to load (a missing optional dependency) is not a test the run could start.
    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }

    // A nested class is named with its enclosing classes, so two nested classes with one name stay apart.
    private static string TypeNameOf(Type type) =>
        type.DeclaringType is { } outer ? TypeNameOf(outer) + "+" + type.Name : type.Name;

    private static IEnumerable<string> CategoriesOf(MemberInfo member) =>
        member
            .GetCustomAttributes(true)
            .OfType<ITraitAttribute>()
            .SelectMany(trait => trait.GetTraits() ?? [])
            .Where(trait => string.Equals(trait.Key, CategoryTrait, StringComparison.Ordinal))
            .Select(trait => trait.Value);

    private static IEnumerable<string> TagsOf(Type type, Assembly assembly)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            foreach (var category in CategoriesOf(current))
            {
                yield return category;
            }
        }

        foreach (
            var trait in assembly
                .GetCustomAttributes()
                .OfType<ITraitAttribute>()
                .SelectMany(trait => trait.GetTraits() ?? [])
                .Where(trait => string.Equals(trait.Key, CategoryTrait, StringComparison.Ordinal))
        )
        {
            yield return trait.Value;
        }
    }
}
