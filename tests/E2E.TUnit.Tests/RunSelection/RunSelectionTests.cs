// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Reports;
using E2E.TUnit.Tests.EngineContract;
using TUnit.Core.Exceptions;
using TUnitContext = global::TUnit.Core.TestContext;

namespace E2E.TUnit.Tests.RunSelection;

/// <summary>A fixture for discovery: its tests never run, so no engine starts.</summary>
[Category("Checkout")]
public sealed class DiscoveredFixture : E2E.TUnit.E2ETest
{
    [Test]
    [Skip("only found by reflection")]
    [Category("Slow")]
    public void Is_found_by_reflection() { }

    [Test]
    [Skip("only found by reflection")]
    [Arguments(1)]
    [Arguments(2)]
    public async Task A_theory_is_one_test(int row) => await Assert.That(row).IsGreaterThan(0);

    [Test, Explicit]
    public void Is_not_judged_when_explicit() { }

    [Test]
    [Retry(2)]
    [Skip("only found by reflection")]
    [SlopwatchSuppress("SW001", "A fixture for discovery: reflection reads it, and it must never run")]
    public void Is_retried_twice() { }

    [Test]
    [Repeat(3)]
    [Skip("only found by reflection")]
    [SlopwatchSuppress("SW001", "A fixture for discovery: reflection reads it, and it must never run")]
    public void Is_repeated_three_times() { }
}

/// <summary>A skip decided when the test runs, by a condition: it is never an outright skip.</summary>
public sealed class SkipWhenRunsAttribute() : SkipAttribute("never runs")
{
    public override Task<bool> ShouldSkip(TestRegisteredContext context) => Task.FromResult(true);
}

/// <summary>A fixture the filters judge: its test is skipped when it runs, by a condition, so no engine starts.</summary>
public sealed class JudgedFixture : E2E.TUnit.E2ETest
{
    [Test]
    [SkipWhenRuns]
    public void Is_judged() { }
}

/// <summary>A fixture the filters left out in its own process: the exclusion is made before the class runs, as a run fixture makes it before the first test.</summary>
public sealed class LeftOutByTheFiltersFixture : E2E.TUnit.E2ETest
{
    [Before(HookType.Class)]
    public static void LeaveOut() =>
        E2E.TUnit.RunSelection.Set(
            new Dictionary<string, string>
            {
                [$"{typeof(LeftOutByTheFiltersFixture).FullName}.{nameof(Is_left_out)}"] = "login.cs did not change",
            }
        );

    [Test, Explicit]
    public void Is_left_out() => Console.Out.WriteLine("body-ran");
}

/// <summary>A fixture whose test would start a session if the filters did not stop it; it only runs when asked for, and the tests call its setup by hand.</summary>
public sealed class LeftOutFixture : E2E.TUnit.E2ETest
{
    [Test, Explicit]
    public void Is_left_out() { }
}

/// <summary>A fixture kept off the default web target: its test skips before its session starts.</summary>
[Platforms("ios")]
public sealed class OffTargetFixture : E2E.TUnit.E2ETest
{
    [Test, Explicit]
    public void Is_off_target() => Console.Out.WriteLine("body-ran");
}

/// <summary>A fixture TUnit builds once per target, read by placement alone: its test is explicit, so none runs.</summary>
[Arguments("web")]
[Arguments("other")]
public sealed class ArgumentTargetFixture(string target) : E2E.TUnit.E2ETest
{
    public static readonly E2EConfig TwoTargets = E2EConfig.Parse(
        """
        {
          "cache": { "mode": "off" },
          "targets": [
            { "name": "web", "platform": "web", "app": { "url": "https://web.test" } },
            { "name": "other", "platform": "web", "app": { "url": "https://other.test" } }
          ]
        }
        """,
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => TwoTargets;

    protected override string TargetName => target;

    [Test, Explicit]
    public void Runs_on_both() { }
}

/// <summary>A fixture with a data source beside its arguments, which placement lists only from what TUnit built; its test is explicit.</summary>
[Arguments("web")]
[MethodDataSource(nameof(More))]
public sealed class DataSourceTargetFixture(string target) : E2E.TUnit.E2ETest
{
    public static string More() => "other";

    protected override E2EConfig Config => ArgumentTargetFixture.TwoTargets;

    protected override string TargetName => target;

    [Test, Explicit]
    public void Runs_on_either() { }
}

/// <summary>Where the run of <see cref="DataSourceLeftOutFixture"/> writes, so a later selection reads its <c>report.json</c>.</summary>
internal static class DataSourceLeftOutResults
{
    private const string RootVariable = "E2E_DATA_SOURCE_LEFT_OUT_ROOT";

    // The nested run is a process of its own: it finds the directory its parent chose through the environment it inherits.
    public static readonly string Root = ChooseRoot();

    private static string ChooseRoot()
    {
        var inherited = Environment.GetEnvironmentVariable(RootVariable);
        if (!string.IsNullOrEmpty(inherited))
        {
            return inherited;
        }

        var root = Path.Combine(Path.GetTempPath(), "e2e-data-source-left-out-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(RootVariable, root);
        return root;
    }

    /// <summary>The two targets with the output directory that holds the fixture's report, so <c>--last-failed</c> reads it.</summary>
    public static E2EConfig ReadingFrom(Type fixture) =>
        E2EConfig.Parse(
            $$"""
            {
              "cache": { "mode": "off" },
              "output": "{{fixture.Name}}",
              "targets": [
                { "name": "web", "platform": "web", "app": { "url": "https://web.test" } },
                { "name": "other", "platform": "web", "app": { "url": "https://other.test" } }
              ]
            }
            """,
            Root,
            _ => null
        );
}

/// <summary>A fixture with a data source beside its arguments, so planning cannot place its test; it passes on web and fails on other.</summary>
[Arguments("web")]
[MethodDataSource(nameof(More))]
public sealed class DataSourceLeftOutFixture(string target) : E2E.TUnit.E2ETest
{
    public static string More() => "other";

    protected override E2EConfig Config => ArgumentTargetFixture.TwoTargets;

    protected override string TargetName => target;

    protected override string? ResultsDirectory =>
        Path.Combine(DataSourceLeftOutResults.Root, GetType().Name, "results");

    protected override IEngineDefinition? CreateEngineDefinition() =>
        DocumentEngine.Create(new DocumentWorld()) with
        {
            Platform = "web",
        };

    [Test, Explicit]
    public async Task Only_on_web() => await Assert.That(TargetName).IsEqualTo("web");
}

/// <summary>A generic fixture, whose type argument names its target; its test is explicit.</summary>
[Arguments(1)]
public sealed class GenericTargetFixture<T>(T value) : E2E.TUnit.E2ETest
{
    protected override E2EConfig Config => ArgumentTargetFixture.TwoTargets;

    protected override string TargetName => value is int ? "other" : "web";

    [Test, Explicit]
    public void Runs_generic() { }
}

/// <summary>An object a class data source gives.</summary>
public sealed class SharedData
{
    public string Target { get; } = "other";
}

/// <summary>A fixture that takes a class data source; its test is explicit.</summary>
[ClassDataSource<SharedData>]
public sealed class ClassDataTargetFixture(SharedData data) : E2E.TUnit.E2ETest
{
    private readonly SharedData _data = data;

    protected override E2EConfig Config => ArgumentTargetFixture.TwoTargets;

    protected override string TargetName => "other";

    [Test, Explicit]
    public void Uses_the_data() => _ = _data;
}

/// <summary>A fixture that reads its target from a class data source's object; its test is explicit.</summary>
[ClassDataSource<SharedData>]
public sealed class TargetFromClassDataFixture(SharedData data) : E2E.TUnit.E2ETest
{
    protected override E2EConfig Config => ArgumentTargetFixture.TwoTargets;

    // Tolerates a null, so planning reads another target than the run does.
    protected override string TargetName => data?.Target ?? "web";

    [Test, Explicit]
    public void Uses_the_datas_target() { }
}

/// <summary>
/// .NET-only (upstream collects tests by running test files): finding the tests of an assembly by reflection, and the test that skips itself
/// when the filters left it out. The tests change the process's list of left-out tests, so they run one at a time.
/// </summary>
[NotInParallel(nameof(RunSelectionTests))]
public sealed class RunSelectionTests
{
    private static string KeyOf(string method) => $"{typeof(DiscoveredFixture).FullName}.{method}";

    [Test]
    public async Task Finds_the_tests_of_the_assembly_with_their_categories_and_skip_reason()
    {
        var found = E2E
            .TUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Single(test => test.Key == KeyOf(nameof(DiscoveredFixture.Is_found_by_reflection)));

        await Assert.That(found.Namespace).IsEqualTo("E2E.TUnit.Tests.RunSelection");
        await Assert.That(found.TypeName).IsEqualTo(nameof(DiscoveredFixture));
        await Assert.That(found.Tags.Order().ToArray()).IsEquivalentTo(["Checkout", "Slow"]);
        await Assert.That(found.SkipReason).IsEqualTo("only found by reflection");
    }

    [Test]
    public async Task Finds_the_line_that_declares_a_test()
    {
        var found = E2E
            .TUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Single(test => test.Key == KeyOf(nameof(DiscoveredFixture.Is_found_by_reflection)));

        var lines = File.ReadAllLines(found.Source!.File);
        await Assert.That(lines[found.Source.Line - 1].Trim()).StartsWith("[Test]");
    }

    [Test]
    public async Task Finds_how_often_a_test_is_retried()
    {
        var found = E2E
            .TUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Where(test => test.TypeName == nameof(DiscoveredFixture))
            .ToDictionary(test => test.Title, test => test.Retries);

        await Assert.That(found[nameof(DiscoveredFixture.Is_retried_twice)]).IsEqualTo(2);
        await Assert.That(found[nameof(DiscoveredFixture.Is_found_by_reflection)]).IsEqualTo(0);
    }

    [Test]
    public async Task Finds_a_theory_once_and_leaves_an_explicit_test_out()
    {
        var methods = E2E
            .TUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Where(test => test.TypeName == nameof(DiscoveredFixture))
            .Select(test => test.Title)
            .ToList();

        await Assert
            .That(methods)
            .IsEquivalentTo([
                nameof(DiscoveredFixture.Is_found_by_reflection),
                nameof(DiscoveredFixture.A_theory_is_one_test),
                nameof(DiscoveredFixture.Is_retried_twice),
                nameof(DiscoveredFixture.Is_repeated_three_times),
            ]);
    }

    [Test]
    public async Task Finds_how_often_a_test_is_repeated()
    {
        var found = E2E
            .TUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Where(test => test.TypeName == nameof(DiscoveredFixture))
            .ToDictionary(test => test.Title, test => test.Repeat);

        // TUnit's [Repeat(n)] runs the test n extra times, as its builder loops repeatCount + 1.
        await Assert.That(found[nameof(DiscoveredFixture.Is_repeated_three_times)]).IsEqualTo(4);
        await Assert.That(found[nameof(DiscoveredFixture.Is_found_by_reflection)]).IsEqualTo(1);
    }

    [Test]
    public async Task Does_not_take_a_conditional_skip_for_an_outright_one()
    {
        var found = E2E
            .TUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Single(test => test.Key == $"{typeof(JudgedFixture).FullName}.{nameof(JudgedFixture.Is_judged)}");

        await Assert.That(found.SkipReason).IsNull();
    }

    [Test]
    public async Task Places_a_test_on_every_target_its_class_arguments_name()
    {
        var discovered = E2E.TUnit.RunSelection.Discover(
            [typeof(ArgumentTargetFixture)],
            typeof(ArgumentTargetFixture).Assembly,
            includeExplicit: true
        );

        var placed = await E2EFixture.PlaceAsync(discovered, ArgumentTargetFixture.TwoTargets);

        await Assert
            .That(placed.Select(test => test.Target?.Name).ToArray())
            .IsEquivalentTo((string?[])["web", "other"]);
    }

    [Test]
    public async Task Leaves_a_test_unplaced_when_a_data_source_passes_the_class_arguments()
    {
        var discovered = E2E.TUnit.RunSelection.Discover(
            [typeof(DataSourceTargetFixture)],
            typeof(DataSourceTargetFixture).Assembly,
            includeExplicit: true
        );

        var placed = await E2EFixture.PlaceAsync(discovered, ArgumentTargetFixture.TwoTargets);

        await Assert.That(placed.Single().Target).IsNull();
    }

    [Test]
    public async Task Leaves_an_unplaced_test_out_on_the_target_it_passed_on_and_runs_it_on_the_other()
    {
        var fixture = typeof(DataSourceLeftOutFixture);
        const string title = nameof(DataSourceLeftOutFixture.Only_on_web);
        var config = DataSourceLeftOutResults.ReadingFrom(fixture);
        try
        {
            // The previous run: the test passes on web and fails on other, even though planning cannot place it.
            _ = await NestedSessionRun.RunAsync(fixture);
            var report = JsonNode.Parse(
                File.ReadAllText(Path.Combine(DataSourceLeftOutResults.Root, fixture.Name, "report.json"))
            )!;
            await Assert
                .That(
                    report["run"]!["results"]!.AsArray().Select(row => $"{row!["targetId"]} {row["status"]}").ToArray()
                )
                .IsEquivalentTo(["web passed", "other failed"]);

            var discovered = await E2EFixture.PlaceAsync(
                E2E.TUnit.RunSelection.Discover([fixture], fixture.Assembly, includeExplicit: true),
                config
            );
            await Assert.That(discovered.Single().Target).IsNull();
            var selection = await HostTestFilters.ExcludeAsync(
                config,
                [],
                null,
                discovered,
                _ => { },
                CancellationToken.None,
                lastFailed: true
            );

            // The unplaced test runs on other, so its web pair is left out on its own: a skipped result for that pair.
            var key = discovered.Single().Key;
            await Assert
                .That(selection.Excluded.Keys.ToArray())
                .IsEquivalentTo([HostTestFilters.LeftOutKey(key, "web")]);
            var result = selection.Results.Single();
            await Assert.That(result.TargetId).IsEqualTo("web");
            await Assert.That(result.Status).IsEqualTo(ResultStatus.Skipped);
            await Assert.That(result.Skip!.Reason).IsEqualTo("did not fail in the last run");
            await Assert.That(result.Selected).IsFalse();

            // Each instance judges its own pair as it starts.
            E2E.TUnit.RunSelection.Set(selection.Excluded);
            await Assert
                .That(E2E.TUnit.RunSelection.ReasonFor(fixture, title, () => "web"))
                .IsEqualTo("did not fail in the last run");
            await Assert.That(E2E.TUnit.RunSelection.ReasonFor(fixture, title, () => "other")).IsNull();
        }
        finally
        {
            E2E.TUnit.RunSelection.Set(new Dictionary<string, string>());
            if (Directory.Exists(DataSourceLeftOutResults.Root))
            {
                Directory.Delete(DataSourceLeftOutResults.Root, recursive: true);
            }
        }
    }

    [Test]
    public async Task Places_a_test_on_every_target_of_the_instances_TUnit_built()
    {
        var discovered = E2E.TUnit.RunSelection.Discover(
            [typeof(DataSourceTargetFixture)],
            typeof(DataSourceTargetFixture).Assembly,
            includeExplicit: true,
            built:
            [
                new(typeof(DataSourceTargetFixture), ["web"]),
                new(typeof(DataSourceTargetFixture), ["other"]),
                new(typeof(DataSourceTargetFixture), ["other"]),
                new(typeof(ArgumentTargetFixture), ["web"]),
            ]
        );

        var placed = await E2EFixture.PlaceAsync(discovered, ArgumentTargetFixture.TwoTargets);

        await Assert
            .That(placed.Select(test => test.Target?.Name).ToArray())
            .IsEquivalentTo((string?[])["web", "other"]);
    }

    [Test]
    public async Task Places_a_test_of_a_generic_fixture_by_the_type_TUnit_closed_it_with()
    {
        var discovered = E2E.TUnit.RunSelection.Discover(
            [typeof(GenericTargetFixture<>)],
            typeof(GenericTargetFixture<>).Assembly,
            includeExplicit: true,
            built: [new(typeof(GenericTargetFixture<int>), [1])]
        );

        var placed = await E2EFixture.PlaceAsync(discovered, ArgumentTargetFixture.TwoTargets);

        await Assert.That(placed.Single().Target?.Name).IsEqualTo("other");
    }

    [Test]
    [Arguments(typeof(ClassDataTargetFixture), "other")]
    [Arguments(typeof(TargetFromClassDataFixture), "web")]
    public async Task Places_a_test_of_a_class_data_source_without_passing_it_the_object(Type fixture, string target)
    {
        var discovered = E2E.TUnit.RunSelection.Discover(
            [fixture],
            fixture.Assembly,
            includeExplicit: true,
            built: [new(fixture, [new SharedData()]), new(fixture, [new SharedData()])]
        );

        var placed = await E2EFixture.PlaceAsync(discovered, ArgumentTargetFixture.TwoTargets);

        await Assert.That(placed.Single().Target?.Name).IsEqualTo(target);
        // Built with a stand-in, so the test stays selected on every target.
        var selection = await HostTestFilters.ExcludeAsync(
            ArgumentTargetFixture.TwoTargets,
            [],
            null,
            placed,
            _ => { },
            CancellationToken.None
        );
        await Assert.That(selection.Pairs!.Select(pair => pair.Target.Name).ToArray()).IsEquivalentTo(["web", "other"]);
    }

    // The assertions would take the skip for a failure, so the skip is read by hand.
    private static string? SkipReasonOf(Type fixture, string method)
    {
        try
        {
            if (E2E.TUnit.RunSelection.ReasonFor(fixture, method, () => "web") is { } reason)
            {
                Skip.Test(reason);
            }

            return null;
        }
        catch (SkipTestException ex)
        {
            return ex.Message;
        }
    }

    [Test]
    public async Task Skips_a_test_the_filters_left_out_with_their_reason()
    {
        E2E.TUnit.RunSelection.Set(new Dictionary<string, string> { [KeyOf("Left_out")] = "login.cs did not change" });
        try
        {
            await Assert.That(SkipReasonOf(typeof(DiscoveredFixture), "Left_out")).IsEqualTo("login.cs did not change");
            await Assert.That(SkipReasonOf(typeof(DiscoveredFixture), "Kept")).IsNull();
        }
        finally
        {
            E2E.TUnit.RunSelection.Set(new Dictionary<string, string>());
        }
    }

    [Test]
    public async Task Keys_a_test_of_a_generic_class_as_discovery_finds_it()
    {
        var found = E2E
            .TUnit.RunSelection.Discover(
                [typeof(GenericTargetFixture<>)],
                typeof(GenericTargetFixture<>).Assembly,
                includeExplicit: true
            )
            .Single();
        E2E.TUnit.RunSelection.Set(new Dictionary<string, string> { [found.Key] = "login.cs did not change" });
        try
        {
            await Assert
                .That(SkipReasonOf(typeof(GenericTargetFixture<int>), "Runs_generic"))
                .IsEqualTo("login.cs did not change");
            await Assert
                .That(E2EFixture.TestFileOf(typeof(GenericTargetFixture<int>)))
                .IsEqualTo(found.Namespace + "." + found.TypeName);
        }
        finally
        {
            E2E.TUnit.RunSelection.Set(new Dictionary<string, string>());
        }
    }

    [Test]
    public async Task Keeps_what_one_run_fixture_left_out_when_another_adds_its_own()
    {
        E2E.TUnit.RunSelection.Set(new Dictionary<string, string> { [KeyOf("A")] = "one" });
        try
        {
            E2E.TUnit.RunSelection.Add(new Dictionary<string, string> { [KeyOf("B")] = "two" });

            await Assert.That(SkipReasonOf(typeof(DiscoveredFixture), "A")).IsEqualTo("one");
            await Assert.That(SkipReasonOf(typeof(DiscoveredFixture), "B")).IsEqualTo("two");
        }
        finally
        {
            E2E.TUnit.RunSelection.Set(new Dictionary<string, string>());
        }
    }

    [Test]
    public async Task Ends_a_test_the_filters_left_out_as_skipped_before_its_session_starts(
        CancellationToken cancellationToken
    )
    {
        var context = TUnitContext.Current!;
        var method = context.Metadata.TestDetails.MethodName;
        E2E.TUnit.RunSelection.Set(
            new Dictionary<string, string>
            {
                [$"{typeof(LeftOutFixture).FullName}.{method}"] = "login.cs did not change",
            }
        );
        try
        {
            // The start hook of the test base class is called by hand, as TUnit calls it; no session exists for it to start when the test is left out.
            string? reason = null;
            try
            {
                await new LeftOutFixture().StartE2ESessionAsync(context, cancellationToken);
            }
            catch (SkipTestException ex)
            {
                reason = ex.Message;
            }

            await Assert.That(reason).IsEqualTo("login.cs did not change");
        }
        finally
        {
            E2E.TUnit.RunSelection.Set(new Dictionary<string, string>());
        }
    }

    [Test]
    public async Task TUnit_skips_a_test_the_filters_left_out_without_running_its_body()
    {
        var (results, output) = await NestedSessionRun.RunAsync(typeof(LeftOutByTheFiltersFixture));

        await Assert.That(results["Is_left_out"].Result).IsEqualTo("Skipped");
        await Assert.That(output).DoesNotContain("body-ran");
    }

    [Test]
    public async Task TUnit_skips_a_test_its_platforms_keep_off_the_target_without_running_its_body()
    {
        var (results, output) = await NestedSessionRun.RunAsync(typeof(OffTargetFixture));

        await Assert.That(results["Is_off_target"].Result).IsEqualTo("Skipped");
        await Assert.That(output).DoesNotContain("body-ran");
    }

    private sealed class LeaveOutJudged(string root, string? changedSince) : E2ERunFixture
    {
        private sealed class Judged : ITestFilter
        {
            public string Name => "judged";

            public Task<TestFilterResult> FilterAsync(
                IReadOnlyList<TestFilterCandidate> tests,
                TestFilterContext context
            ) =>
                Task.FromResult(
                    new TestFilterResult
                    {
                        Exclude = tests
                            .Where(test => test.TitlePath[0] == nameof(JudgedFixture))
                            .ToDictionary(test => test.Id, _ => "left out"),
                    }
                );
        }

        protected override IReadOnlyList<ITestFilter> Filters => [new Judged()];

        protected override string? ChangedSince => changedSince;

        protected override E2EConfig Config => E2EConfig.Parse("{}", root, _ => null);
    }

    [Test]
    public async Task The_run_fixture_leaves_out_what_the_filters_name_and_reports_it(
        CancellationToken cancellationToken
    )
    {
        var dir = FeatureRepo();
        try
        {
            await new LeaveOutJudged(dir, "main").InitializeAsync(
                typeof(RunSelectionTests).Assembly,
                cancellationToken
            );

            await Assert
                .That(SkipReasonOf(typeof(JudgedFixture), nameof(JudgedFixture.Is_judged)))
                .IsEqualTo("left out");
            var run = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, ".e2e", "report.json")))!["run"]!;
            await Assert.That((string)run["filters"]![0]!["name"]!).IsEqualTo("judged");
            var result = run["results"]!.AsArray().Single()!;
            await Assert.That((string)result["skip"]!["cause"]!).IsEqualTo("filtered");
            await Assert.That((string)result["skip"]!["filter"]!).IsEqualTo("judged");
            await Assert.That((bool)result["selected"]!).IsFalse();
            await Assert.That((int)run["changes"]!["files"]!).IsEqualTo(1);
        }
        finally
        {
            E2E.TUnit.RunSelection.Set(new Dictionary<string, string>());
            DeleteRepo(dir);
        }
    }

    [Test]
    public async Task The_run_fixture_filters_nothing_without_a_base_ref(CancellationToken cancellationToken)
    {
        var dir = FeatureRepo();
        try
        {
            await new LeaveOutJudged(dir, null).InitializeAsync(typeof(RunSelectionTests).Assembly, cancellationToken);

            await Assert.That(SkipReasonOf(typeof(JudgedFixture), nameof(JudgedFixture.Is_judged))).IsNull();
            await Assert.That(File.Exists(Path.Combine(dir, ".e2e", "report.json"))).IsFalse();
        }
        finally
        {
            DeleteRepo(dir);
        }
    }

    [Test]
    public async Task A_project_with_no_run_fixture_runs_none_of_the_hook()
    {
        // The hook of a library runs for every project that references it, so it is opt-in: only a public class derived from E2ERunFixture
        // with a public parameterless constructor takes part. LeaveOutJudged has constructor arguments, so it does not.
        await Assert.That(E2ERunFixture.DeclaredIn(typeof(E2ERunFixture).Assembly)).IsEmpty();
        await Assert
            .That(E2ERunFixture.DeclaredIn(typeof(RunSelectionTests).Assembly).Select(fixture => fixture.GetType()))
            .IsEquivalentTo([typeof(RunHookProbe)]);
    }

    [Test]
    public async Task The_hook_starts_the_run_fixture_a_project_declares()
    {
        var (_, output) = await NestedSessionRun.RunAsync(typeof(RunHookProbeTests));

        await Assert.That(output).Contains("run-fixture-started");
    }

    private static string FeatureRepo()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-filtered-run-").FullName;
        Git(dir, "init", "--quiet", "--initial-branch=main");
        File.WriteAllText(Path.Combine(dir, "a.txt"), "a\n");
        Git(dir, "add", ".");
        Git(dir, "commit", "--quiet", "-m", "base");
        Git(dir, "checkout", "--quiet", "-b", "feature");
        File.WriteAllText(Path.Combine(dir, "a.txt"), "b\n");
        Git(dir, "commit", "--quiet", "-am", "feature");
        return dir;
    }

    // Git writes its objects read-only, which a recursive delete on Windows refuses.
    private static void DeleteRepo(string dir)
    {
        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(dir, true);
    }

    private static void Git(string dir, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (
            var arg in new[]
            {
                "-c",
                "user.name=t",
                "-c",
                "user.email=t@example.com",
                "-c",
                "commit.gpgsign=false",
            }.Concat(args)
        )
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        // Both streams are read together, and the wait is bound: a git that waits on a prompt must not hang the run.
        var output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            throw new System.TimeoutException($"git {string.Join(' ', args)} did not finish in 60 seconds");
        }

        output.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)} exited with {process.ExitCode}");
        }
    }
}

/// <summary>The one run fixture this project declares. It does nothing but note, in a nested run, that the hook started it.</summary>
public sealed class RunHookProbe : E2ERunFixture
{
    protected override E2EConfig Config
    {
        get
        {
            if (Environment.GetEnvironmentVariable(NestedSessionRun.ExitFileVariable) is { Length: > 0 } file)
            {
                File.AppendAllText(file, "run-fixture-started" + Environment.NewLine);
            }

            return E2EConfig.Parse("{}", AppContext.BaseDirectory, _ => null);
        }
    }
}

/// <summary>A test with no session, for the nested run that checks the run fixture starts.</summary>
public sealed class RunHookProbeTests
{
    [Test, Explicit]
    public Task Runs() => Task.CompletedTask;
}
