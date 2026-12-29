// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Internal;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Execution;

namespace E2E.NUnit;

/// <summary>
/// The tests the test filters left out of this run, and how an assembly's tests are found for them (.NET-only: upstream's host applies
/// <c>filterSelection</c> to the collected files; NUnit has no collection step, so the tests are found by reflection). The selection is
/// made once, by <see cref="E2ERunFixture"/>, and each <see cref="E2ETest"/> skips itself at its start.
/// </summary>
internal static class RunSelection
{
    private static IReadOnlyDictionary<string, string> _excluded = new Dictionary<string, string>(
        StringComparer.Ordinal
    );

    private static IReadOnlyDictionary<string, double> _relevance = new Dictionary<string, double>(
        StringComparer.Ordinal
    );

    private static readonly Lock Gate = new();

    /// <summary>Keeps the scores the test filters gave the tests of this run, by test key, for <see cref="OrderByRelevance"/>.</summary>
    public static void SetRelevance(IReadOnlyDictionary<string, double> relevance) =>
        Volatile.Write(ref _relevance, relevance);

    /// <summary>
    /// The work item NUnit is running the setup of, when it can be reached: the executing worker keeps it in a private field, so a NUnit that renames the
    /// field gives null and the tests keep NUnit's order. NUnit builds the work items of the whole tree before any fixture runs, so this is the only
    /// place the order can still change (.NET-only; upstream's runner orders its own work plans).
    /// </summary>
    internal static CompositeWorkItem? CurrentWorkItem()
    {
        if (TestExecutionContext.CurrentContext.TestWorker is not { } worker)
        {
            return null;
        }

        try
        {
            // A nested fixture that NUnit runs directly leaves the enclosing item in the worker, whose children NUnit is walking.
            return
                typeof(TestWorker)
                    .GetField("_currentWorkItem", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.GetValue(worker)
                    is CompositeWorkItem item
                && ReferenceEquals(item.Test, TestExecutionContext.CurrentContext.CurrentTest)
                ? item
                : null;
        }
        catch (Exception ex) when (ex is TargetException or ArgumentException or FieldAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Starts the likeliest tests first (upstream's <c>orderWorkPlans</c>). Puts the children of <paramref name="item"/> and of every suite below it in
    /// descending order of the relevance band (<c>relevanceBand</c>) of their best-scored test, in a stable sort that leaves an <c>[Order]</c> ranking,
    /// such as the one of <see cref="E2ESetupAttribute"/>, ahead of it.
    /// </summary>
    internal static void OrderByRelevance(CompositeWorkItem item)
    {
        foreach (var child in item.Children.OfType<CompositeWorkItem>())
        {
            OrderByRelevance(child);
        }

        // NUnit puts a test or fixture after the one it depends on; the order it gave then stays.
        if (item.Children.Any(child => HasDependency(child.Test)))
        {
            return;
        }

        var ordered = item
            .Children.OrderBy(child =>
                child.Test.Properties.Get(PropertyNames.Order) is int order ? order : int.MaxValue
            )
            .ThenByDescending(BandOf)
            .ToList();
        item.Children.Clear();
        item.Children.AddRange(ordered);
    }

    private static bool HasDependency(ITest test) =>
        test.Method?.GetCustomAttributes<DependsOnTestAttribute>(true).Any() == true
        || test.TypeInfo?.Type.GetCustomAttributes<DependsOnFixtureAttribute>(true).Any() == true;

    // A suite ranks by the work items that will run, so a test the filter dropped does not lift it.
    private static int BandOf(WorkItem item) =>
        item is CompositeWorkItem composite
            ? composite.Children.Count == 0
                ? 0
                : composite.Children.Max(BandOf)
            : BandOf(item.Test);

    private static int BandOf(ITest test)
    {
        return
            test.TypeInfo?.Type is { } type
            && test.Method?.Name is { } method
            && Volatile.Read(ref _relevance).TryGetValue(KeyOf(type, method), out var score)
            ? Units.RelevanceBand(score)
            : 0;
    }

    public static void Set(IReadOnlyDictionary<string, string> excluded) => Volatile.Write(ref _excluded, excluded);

    /// <summary>Adds what one run fixture left out to what the others did, so a second <c>[SetUpFixture]</c> in the assembly never lifts an exclusion.</summary>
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

    /// <summary>Why the filters left the test out on <paramref name="target"/>; null when it runs.</summary>
    public static string? ReasonFor(Type fixture, string? method, Func<string> target) =>
        method is not null
            ? HostTestFilters.ReasonFor(Volatile.Read(ref _excluded), KeyOf(fixture, method), target)
            : null;

    private static string KeyOf(Type fixture, string method) => E2EFixture.TestFileOf(fixture) + "." + method;

    /// <summary>The tests of <paramref name="assembly"/>: every method of a concrete <see cref="E2ETest"/> that NUnit runs, a parameterized one once.</summary>
    public static IReadOnlyList<DiscoveredTest> Discover(Assembly assembly) =>
        Discover(LoadableTypes(assembly).Where(type => !IsExplicit(type)), assembly);

    /// <summary>The tests of <paramref name="types"/>, whose assembly's categories they carry.</summary>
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
            var typeTags = TagsOf(type, assembly);
            foreach (
                var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Where(IsTest)
                    .Where(method => includeExplicit || !IsExplicit(method))
                    .OrderBy(method => method.MetadataToken)
            )
            {
                found.Add(
                    new DiscoveredTest(
                        KeyOf(type, method.Name),
                        type.Namespace ?? "",
                        TypeNameOf(type),
                        method.Name,
                        [
                            .. typeTags,
                            .. method.GetCustomAttributes<CategoryAttribute>(true).Select(category => category.Name),
                        ],
                        method.GetCustomAttribute<FixmeAttribute>(true) is { } fixme
                            ? E2E.Internal.Skip.FixmeReason(fixme.Reason)
                            : (
                                method.GetCustomAttribute<IgnoreAttribute>(true)
                                ?? type.GetCustomAttribute<IgnoreAttribute>(true)
                            )?.Reason,
                        method.IsDefined(typeof(FixmeAttribute), true),
                        type.IsDefined(typeof(SerialAttribute), true),
                        FailErrorOf(type, method),
                        HostTestFilters.OnlyMarkers(type, method, typeof(OnlyAttribute), KeyOf(type, method.Name)),
                        Scope: TestTargetOptions.Of(type, method, around =>
                            around.IsDefined(typeof(SerialAttribute), true)
                        ),
                        Saves: SessionAttributes.Saves(method),
                        Session: SessionAttributes.Restore(type, method),
                        Fixture: type,
                        Method: method,
                        Constructions: () => ConstructionsOf(type),
                        Retries: RetriesOf(method),
                        Source: E2E.Internal.Source.OfMethod(method),
                        Repeat: RepeatOf(method)
                    )
                );
            }
        }

        return found;
    }

    /// <summary>The types NUnit closes the generic class <paramref name="definition"/> with.</summary>
    public static IReadOnlyList<Type> CloseGeneric(Type definition) =>
        [.. ConstructionsOf(definition).Select(each => each.Fixture).Distinct()];

    /// <summary>The full name NUnit gives the fixture it builds of <paramref name="fixture"/>, a closed generic class, with no arguments.</summary>
    public static string? FixtureNameOf(Type fixture) =>
        SuitesOf(fixture.GetGenericTypeDefinition())
            .FirstOrDefault(suite => suite.TypeInfo!.Type == fixture && suite.Arguments.Length == 0)
            ?.FullName;

    // Each fixture NUnit builds of the class, from [TestFixture(...)] and [TestFixtureSource], which NUnit's own builders read, so a
    // generic class comes closed; an ignored or explicit one runs no test here. No test case is built, so no [TestCaseSource] runs again.
    private static IEnumerable<FixtureConstruction> ConstructionsOf(Type type) =>
        SuitesOf(type).Select(suite => new FixtureConstruction(suite.TypeInfo!.Type, suite.Arguments));

    private static IEnumerable<TestSuite> SuitesOf(Type type) =>
        FixtureBuildersOf(type)
            .SelectMany(builder => builder.BuildFrom(new TypeWrapper(type), NoTestCases.Instance))
            // A source's fixtures come inside one suite for them all.
            .SelectMany(suite => suite is ParameterizedFixtureSuite source ? source.Tests.Cast<TestSuite>() : [suite])
            .Where(suite =>
                suite.RunState == RunState.Runnable || (suite.RunState == RunState.Explicit && IsExplicit(type))
            );

    // As NUnit's DefaultSuiteBuilder: the attributes of the nearest class that has any, so a base class's do not add to a derived one's.
    private static IEnumerable<IFixtureBuilder2> FixtureBuildersOf(Type type)
    {
        for (var current = (Type?)type; current is not null; current = current.BaseType)
        {
            var builders = current.GetCustomAttributes(false).OfType<IFixtureBuilder2>().ToList();
            if (builders.Count > 0)
            {
                return builders;
            }
        }

        return [];
    }

    private sealed class NoTestCases : IPreFilter
    {
        public static readonly NoTestCases Instance = new();

        public bool IsMatch(Type type) => true;

        public bool IsMatch(Type type, MethodInfo method) => false;
    }

    // [Retry(n)] is n tries, so n - 1 retries. A derived attribute may count otherwise; it retries at least once.
    private static int RetriesOf(MethodInfo method) =>
        method
            .GetCustomAttributesData()
            .FirstOrDefault(data => typeof(RetryAttribute).IsAssignableFrom(data.AttributeType)) switch
        {
            // An override inherits the attribute, which the data of the method does not list.
            null => method.IsDefined(typeof(RetryAttribute), true) ? 1 : 0,
            { AttributeType: var type, ConstructorArguments: [{ Value: int tries }, ..] }
                when type == typeof(RetryAttribute) => Math.Max(0, tries - 1),
            _ => 1,
        };

    // [Repeat(n)] runs the test n times; NUnit keeps the count in a private field, so the constructor argument is read as Retry does.
    private static int RepeatOf(MethodInfo method) =>
        method
            .GetCustomAttributesData()
            .FirstOrDefault(data => typeof(RepeatAttribute).IsAssignableFrom(data.AttributeType)) switch
        {
            null => 1,
            { ConstructorArguments: [{ Value: int count }, ..] } => Math.Max(1, count),
            _ => 1,
        };

    /// <summary>
    /// Why the <c>E2E.Fail</c> marks of a test are refused at collection, or null (upstream's registry checks, <c>collect/registry.ts</c>): a value that is not a
    /// reason string, a mark on or inside a <c>[Serial]</c> fixture (the fixture, or a test in it), and a <c>[Serial]</c> fixture inside a marked one.
    /// </summary>
    internal static string? FailErrorOf(Type fixture, MethodInfo method)
    {
        var own = MarksOf(fixture).Select(mark => (mark, "describe options")).ToList();
        own.AddRange(MarksOf(method).Select(mark => (mark, "test options")));
        foreach (var (mark, label) in own)
        {
            if (ExpectedFailureMarks.FailOptionError(mark, label) is { } error)
            {
                return error;
            }
        }

        var outer = new List<object?>();
        for (var around = fixture.DeclaringType; around is not null; around = around.DeclaringType)
        {
            outer.AddRange(MarksOf(around));
        }

        foreach (var mark in outer)
        {
            if (ExpectedFailureMarks.FailOptionError(mark, "describe options") is { } error)
            {
                return error;
            }
        }

        return fixture.IsDefined(typeof(SerialAttribute), true)
            ? ExpectedFailureMarks.SerialFailError(own.Count > 0, outer.Count > 0)
            : null;
    }

    private static IEnumerable<object?> MarksOf(MemberInfo member) =>
        member
            .GetCustomAttributes<PropertyAttribute>(true)
            .SelectMany(attribute =>
                attribute.Properties[NUnitSessionTestRunner.ExpectedFailureProperty].Cast<object?>()
            );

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

    private static bool IsTest(MethodInfo method) =>
        method.IsDefined(typeof(TestAttribute), true)
        || method.IsDefined(typeof(TestCaseAttribute), true)
        || method.IsDefined(typeof(TestCaseSourceAttribute), true)
        || method.IsDefined(typeof(TheoryAttribute), true);

    private static bool IsExplicit(MemberInfo member) => member.IsDefined(typeof(ExplicitAttribute), true);

    // A nested class is named with its enclosing classes, so two nested classes with one name stay apart.
    private static string TypeNameOf(Type type) =>
        type.DeclaringType is { } outer ? TypeNameOf(outer) + "+" + type.Name : type.Name;

    private static IEnumerable<string> TagsOf(Type type, Assembly assembly)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            foreach (var category in current.GetCustomAttributes<CategoryAttribute>(true))
            {
                yield return category.Name;
            }
        }

        foreach (var category in assembly.GetCustomAttributes<CategoryAttribute>())
        {
            yield return category.Name;
        }
    }
}
