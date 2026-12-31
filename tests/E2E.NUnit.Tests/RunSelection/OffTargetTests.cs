// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.NUnit.Tests.SkipAfterFailure;
using E2E.Reports;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.RunSelection;

/// <summary>
/// .NET-only (upstream's runner schedules no off-target pair; upstream's <c>select.test.ts</c> covers the rule in <c>SelectTests</c>): a
/// framework run skips a test its <c>[Platforms]</c> or <c>[Targets]</c> keep off the target, with no filter, <c>[Only]</c>, or <c>[Fixme]</c>.
/// </summary>
public sealed class OffTargetTests
{
    [OneTimeTearDown]
    public void RemoveResults() => OffTargetResults.Clear();

    [TestCase(nameof(OffTargetFixture.Ios_only), "platform-unavailable", "test declares platforms [ios]")]
    [TestCase(nameof(OffTargetFixture.Other_target_only), "target-unavailable", "test declares targets [other]")]
    [TestCase(nameof(OffTargetFixture.Ios_only_fixme), "platform-unavailable", "test declares platforms [ios]")]
    [TestCase(nameof(OffTargetSerialFixture.Serial_member), "platform-unavailable", "test declares platforms [ios]")]
    public void Skips_an_off_target_test_before_its_body_and_reports_it(string test, string cause, string reason)
    {
        var verdict = NestedRun.Run(test);
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Skipped), verdict.Message);
        Assert.That(verdict.Message, Does.EndWith(reason));

        var fixture = test.StartsWith("Serial", StringComparison.Ordinal)
            ? typeof(OffTargetSerialFixture)
            : typeof(OffTargetFixture);
        var report = JsonNode.Parse(File.ReadAllText(OffTargetResults.ReportOf(fixture)))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        var result = report["run"]!["results"]!
            .AsArray()
            .Single(each => (string)each!["titlePath"]!.AsArray()[^1]! == fixture.FullName + "." + test)!;
        Assert.That((string?)result["status"], Is.EqualTo("skipped"));
        Assert.That((string?)result["skip"]!["cause"], Is.EqualTo(cause));
        Assert.That((bool)result["selected"]!, Is.False);
        Assert.That(result["attempts"]!.AsArray(), Is.Empty);
    }

    [Test]
    public void Runs_a_test_the_target_matches()
    {
        var verdict = NestedRun.Run(nameof(OffTargetFixture.Web_here));
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Passed), verdict.Message);
    }

    [Test]
    public void Refuses_a_target_the_config_does_not_declare()
    {
        var verdict = NestedRun.Run(nameof(OffTargetFixture.Unknown_target));
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Failed), verdict.Message);
        Assert.That(verdict.Message, Does.Contain("names target \"wbe\", which targets does not define"));
        Assert.That(verdict.Message, Does.Not.Contain("must never run"));
    }

    [Test]
    public void Refuses_a_session_consumer_whose_setup_test_is_off_target()
    {
        var verdict = NestedRun.Run(nameof(OffTargetConsumerFixture.Consumes));
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Failed), verdict.Message);
        Assert.That(
            verdict.Message,
            Does.Contain("is required by a session consumer but cannot run on target \"web\"")
        );
    }

    [Test]
    public async Task Plans_each_test_on_its_fixtures_target_and_leaves_off_target_ones_out()
    {
        var discovered = await Placed(typeof(SecondTargetFixture));
        var plans = new List<PlanEvent>();
        var collected = new List<CollectedEvent>();
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("off-target plan", runEvent =>
            {
                if (runEvent.Fact is PlanEvent plan)
                {
                    plans.Add(plan);
                }
                else if (runEvent.Fact is CollectedEvent found)
                {
                    collected.Add(found);
                }
            }));

        HostRun.Planned(
            "web",
            discovered,
            new Dictionary<string, string>(StringComparer.Ordinal),
            OffTargetResults.Config.ProjectRoot
        );

        var file = typeof(SecondTargetFixture).FullName!;
        var planned = plans.SelectMany(plan => plan.Files).Where(each => each.File == file).ToList();
        Assert.That(planned.Select(each => (each.Target, each.Tests)), Is.EqualTo(new[] { ("other", 2) }));
        var keptOff = collected
            .SelectMany(each => each.Tests)
            .Single(each => each.File == file && each.Title == nameof(SecondTargetFixture.Kept_off));
        Assert.That(keptOff.Target, Is.EqualTo("other"));
        Assert.That(keptOff.Disposition, Is.EqualTo(Disposition.Filtered));
        Assert.That(keptOff.Reason, Is.EqualTo("test declares targets [web]"));
    }

    [Test]
    public async Task Selects_each_test_on_its_fixtures_target_alone()
    {
        var discovered = await Placed(typeof(SecondTargetFixture));

        var selection = await HostTestFilters.ExcludeAsync(
            OffTargetResults.Config,
            [],
            null,
            discovered,
            _ => { },
            CancellationToken.None
        );

        Assert.That(selection.Results.Select(result => result.TargetId), Is.EqualTo(new[] { "other" }));
        Assert.That(selection.Targets!.Select(target => target.Name), Is.EqualTo(new[] { "other" }));
    }

    [Test]
    public async Task Refuses_a_consumer_whose_setup_fixture_runs_on_another_target()
    {
        var discovered = await Placed(typeof(SecondTargetFixture));
        var setup = discovered[0] with
        {
            Key = "setup",
            TypeName = "SignInSetup",
            Title = "Signs_in",
            Saves = ["signed in"],
            Scope = null,
            Target = OffTargetResults.Config.Targets[0],
        };
        var consumer = discovered.Single(each => each.Title == nameof(SecondTargetFixture.Runs_here)) with
        {
            Scope = new TestTargetOptions { Sessions = ["signed in"] },
        };

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            HostTestFilters.ExcludeAsync(
                OffTargetResults.Config,
                [],
                null,
                [setup, consumer],
                _ => { },
                CancellationToken.None
            )
        );

        Assert.That(refused!.Message, Does.Contain("whose fixture runs on target \"web\""));
    }

    [Test]
    public async Task Selects_a_test_of_unknown_target_on_every_target()
    {
        var discovered = await Placed(typeof(SecondTargetFixture));
        var runs = discovered.Single(each => each.Title == nameof(SecondTargetFixture.Runs_here));
        var setup = runs with { Key = "setup", TypeName = "SignInSetup", Title = "Signs_in", Saves = ["signed in"] };
        var consumer = runs with
        {
            Target = null,
            Scope = new TestTargetOptions { Sessions = ["signed in"] },
        };

        var selection = await HostTestFilters.ExcludeAsync(
            OffTargetResults.Config,
            [],
            null,
            [setup, consumer],
            _ => { },
            CancellationToken.None
        );

        Assert.That(selection.Excluded, Is.Empty);
        Assert.That(selection.Targets!.Select(target => target.Name), Is.EqualTo(new[] { "web", "other" }));
        Assert.That(
            selection.Pairs!.Where(pair => pair.Test.Title == runs.Title).Select(pair => pair.Target.Name),
            Is.EqualTo(new[] { "web", "other" })
        );
    }

    [Test]
    public async Task Leaves_a_test_out_on_the_target_it_passed_on_and_runs_it_on_the_other()
    {
        var fixture = typeof(PartlyLeftOutFixture);
        var title = nameof(PartlyLeftOutFixture.Passes_on_web_only);
        // The previous run: the test passes on web and fails on other.
        _ = NestedRun.RunAll(title);

        var config = OffTargetResults.ReadingFrom(fixture);
        var selection = await HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            await Placed(fixture),
            _ => { },
            CancellationToken.None,
            lastFailed: true
        );
        await HostTestFilters.WriteReportAsync(config, selection, CancellationToken.None, OffTargetResults.Of(fixture));

        E2E.NUnit.RunSelection.Add(selection.Excluded);
        IReadOnlyList<ITestResult> verdicts;
        try
        {
            verdicts = NestedRun.RunAll(title);
        }
        finally
        {
            E2E.NUnit.RunSelection.Set(new Dictionary<string, string>());
        }

        Assert.That(
            verdicts.Select(verdict => verdict.ResultState.Status),
            Is.EquivalentTo(new[] { TestStatus.Skipped, TestStatus.Failed }),
            string.Join("\n", verdicts.Select(verdict => verdict.Message))
        );
        Assert.That(
            verdicts.Single(verdict => verdict.ResultState.Status == TestStatus.Skipped).Message,
            Does.EndWith("did not fail in the last run")
        );
        var report = JsonNode.Parse(File.ReadAllText(OffTargetResults.ReportOf(fixture)))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        var rows = report["run"]!["results"]!
            .AsArray()
            .Select(each => ((string?)each!["targetId"], (string?)each["status"]))
            .ToList();
        // Both runs share this process, and the rerun's skipped web row has the id of the first run's passed one, which it does not replace.
        Assert.That(rows, Is.EquivalentTo(new[] { ("web", "passed"), ("other", "failed") }));
    }

    [Test]
    public async Task Gives_a_left_out_case_the_id_its_executed_row_gets()
    {
        var fixture = typeof(TitledLeftOutFixture);
        var selection = await HostTestFilters.ExcludeAsync(
            OffTargetResults.Config,
            [],
            null,
            await Placed(fixture),
            _ => { },
            CancellationToken.None
        );
        await HostTestFilters.WriteReportAsync(
            OffTargetResults.Config,
            selection,
            CancellationToken.None,
            OffTargetResults.Of(fixture)
        );
        var method = nameof(TitledLeftOutFixture.Not_ready_case);
        // Before any instance runs, the row has the title a class built with no arguments would give it.
        AssertRows(fixture, fixture.FullName + "." + method);

        E2E.NUnit.RunSelection.Add(selection.Excluded);
        try
        {
            _ = NestedRun.RunAll(method);
        }
        finally
        {
            E2E.NUnit.RunSelection.Set(new Dictionary<string, string>());
        }

        AssertRows(
            fixture,
            fixture.FullName + "(\"web\")." + method + "(1)",
            fixture.FullName + "(\"web\")." + method + "(2)"
        );
    }

    // The rows of the fixture's report are those a session titled `titles` would write on web.
    private static void AssertRows(Type fixture, params string[] titles)
    {
        var report = JsonNode.Parse(File.ReadAllText(OffTargetResults.ReportOf(fixture)))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        var rows = report["run"]!["results"]!
            .AsArray()
            .Select(row =>
                (
                    Id: (string?)row!["id"],
                    Title: (string?)row!["titlePath"]!.AsArray().Single(),
                    File: (string?)row!["file"],
                    Source: (string?)row!["source"]!["file"]
                )
            )
            .ToList();
        Assert.That(rows.Select(row => row.Title), Is.EquivalentTo(titles));
        foreach (var row in rows)
        {
            Assert.That(row.Id, Is.EqualTo(AttemptReport.ResultId(fixture.FullName!, row.Title!, "web")));
            Assert.That(row.File, Is.EqualTo(row.Source));
        }
    }

    [Test]
    public async Task Leaves_an_unplaced_test_out_on_the_target_it_passed_on_and_runs_it_on_the_other()
    {
        var fixture = typeof(UnplacedLeftOutFixture);
        var title = nameof(UnplacedLeftOutFixture.Only_on_web);
        // The previous run: the test passes on web and fails on other, even though the test is unplaced.
        _ = NestedRun.RunAll(title);

        var config = OffTargetResults.ReadingFrom(fixture);
        var discovered = await Placed(fixture);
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
        var key = discovered.Single(test => test.Title == title).Key;
        Assert.That(selection.Excluded.Count, Is.EqualTo(1));
        Assert.That(selection.Excluded.TryGetValue(HostTestFilters.LeftOutKey(key, "web"), out var reason), Is.True);
        Assert.That(reason, Is.EqualTo("did not fail in the last run"));
        Assert.That(selection.Results, Has.Count.EqualTo(1));
        var result = selection.Results[0];
        Assert.That(result.TargetId, Is.EqualTo("web"));
        Assert.That(result.Status, Is.EqualTo(ResultStatus.Skipped));
        Assert.That(result.Skip!.Reason, Is.EqualTo("did not fail in the last run"));
        Assert.That(result.Selected, Is.False);
    }

    [Test]
    public void Reports_a_fixme_test_on_its_fixtures_target()
    {
        var verdict = NestedRun.Run(nameof(SecondTargetFixture.Fixme_here));

        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Skipped), verdict.Message);
        AssertReportedOnSecondTarget(nameof(SecondTargetFixture.Fixme_here), "fixme");
    }

    [Test]
    public async Task Reports_a_failed_setup_on_the_fixtures_target()
    {
        var test = (await Placed(typeof(SecondTargetFixture))).Single(each =>
            each.Title == nameof(SecondTargetFixture.Runs_here)
        );

        await HostTestFilters.ReportSetupFailedAsync(
            OffTargetResults.Config,
            test,
            new SetupFailedException("signed in", "signs-in", "the setup failed"),
            test.Target!,
            OffTargetResults.Of(typeof(SecondTargetFixture)),
            CancellationToken.None
        );

        AssertReportedOnSecondTarget(nameof(SecondTargetFixture.Runs_here), "setup-failed");
    }

    [Test]
    public async Task Places_a_test_on_every_target_its_fixtures_arguments_name()
    {
        var discovered = await Placed(typeof(ArgumentTargetFixture));

        Assert.That(
            discovered.Select(test => (test.Title, test.Target?.Name, test.OffTarget?.Reason)),
            Is.EqualTo(
                new (string, string?, string?)[]
                {
                    (nameof(ArgumentTargetFixture.Runs_on_both), "web", null),
                    (nameof(ArgumentTargetFixture.Runs_on_both), "other", null),
                    (nameof(ArgumentTargetFixture.Web_only), "web", null),
                    (nameof(ArgumentTargetFixture.Web_only), "other", "test declares targets [web]"),
                }
            )
        );

        var selection = await HostTestFilters.ExcludeAsync(
            OffTargetResults.Config,
            [],
            null,
            discovered,
            _ => { },
            CancellationToken.None
        );

        Assert.That(selection.Excluded, Is.Empty);
        Assert.That(
            selection
                .Pairs!.Where(pair => pair.Disposition == Disposition.Run)
                .Select(pair => (pair.Test.Title, pair.Target.Name)),
            Is.EquivalentTo(
                new[]
                {
                    (nameof(ArgumentTargetFixture.Runs_on_both), "web"),
                    (nameof(ArgumentTargetFixture.Web_only), "web"),
                    (nameof(ArgumentTargetFixture.Runs_on_both), "other"),
                }
            )
        );
    }

    [Test]
    public async Task Places_a_test_of_a_sourced_fixture_on_the_target_the_source_names()
    {
        var discovered = await Placed(typeof(SourcedTargetFixture));

        Assert.That(discovered.Select(test => test.Target?.Name), Is.EqualTo(new[] { "other" }));
    }

    [Test]
    public async Task Places_a_test_of_a_generic_fixture_on_every_target_its_type_arguments_name()
    {
        var discovered = await Placed(typeof(GenericTargetFixture<>));

        Assert.That(discovered.Select(test => test.Target?.Name), Is.EquivalentTo(new[] { "web", "other" }));
    }

    [Test]
    public async Task Places_a_derived_fixture_by_its_own_arguments_alone()
    {
        var discovered = await Placed(typeof(DerivedTargetFixture));

        Assert.That(discovered.Select(test => test.Target?.Name), Is.EqualTo(new[] { "other" }));
    }

    [Test]
    public async Task Leaves_a_test_unplaced_when_an_instance_cannot_be_built()
    {
        var discovered = await Placed(typeof(HalfReadableTargetFixture));

        Assert.That(discovered.Select(test => test.Target?.Name), Is.EqualTo(new string?[] { null }));
    }

    [Test]
    public async Task Leaves_an_unplaced_test_when_one_of_its_instances_cannot_be_built()
    {
        var discovered = await Placed(typeof(UnplacedLeftOutFixture));

        Assert.That(discovered.Select(test => test.Target?.Name), Is.EqualTo(new string?[] { null }));
    }

    [Test]
    public void Keeps_a_result_and_a_trace_for_each_target_a_class_runs_on()
    {
        var verdicts = NestedRun.RunAll(nameof(TwoTargetRunFixture.Passes_on_both));
        Assert.That(verdicts, Has.Count.EqualTo(2));
        Assert.That(verdicts.Select(verdict => verdict.ResultState.Status), Is.All.EqualTo(TestStatus.Passed));

        var report = JsonNode.Parse(File.ReadAllText(OffTargetResults.ReportOf(typeof(TwoTargetRunFixture))))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        var title = typeof(TwoTargetRunFixture).FullName + "." + nameof(TwoTargetRunFixture.Passes_on_both);
        var rows = report["run"]!["results"]!
            .AsArray()
            .Select(result =>
                (
                    Target: (string?)result!["targetId"],
                    Id: (string?)result!["id"],
                    Title: (string)result!["titlePath"]!.AsArray()[0]!
                )
            )
            .ToList();
        Assert.That(rows.Select(row => row.Target), Is.EquivalentTo(new[] { "web", "other" }));
        Assert.That(rows.Select(row => row.Title), Is.All.EqualTo(title));
        Assert.That(rows.Select(row => row.Id).Distinct().Count(), Is.EqualTo(2));
        // The two instances wrote their trace pages in different artifact directories; neither replaced the other.
        var traces = Directory.GetFiles(
            OffTargetResults.Of(typeof(TwoTargetRunFixture)),
            "trace.md",
            SearchOption.AllDirectories
        );
        Assert.That(traces, Has.Length.EqualTo(2));
        Assert.That(traces.Select(Path.GetDirectoryName).Distinct().Count(), Is.EqualTo(2));
        foreach (var row in rows)
        {
            Assert.That(
                row.Id,
                Is.EqualTo(AttemptReport.ResultId(typeof(TwoTargetRunFixture).FullName!, title, row.Target!))
            );
            var trace = Path.Combine(
                OffTargetResults.Of(typeof(TwoTargetRunFixture)),
                AttemptReport.ResultSegmentOf(typeof(TwoTargetRunFixture).FullName!, title, row.Target!),
                "trace.md"
            );
            Assert.That(File.Exists(trace), Is.True, trace);
        }
    }

    [Test]
    public async Task Reports_a_test_left_out_on_every_target_once_for_each_target()
    {
        var discovered = await Placed(typeof(FixmeTargetFixture));
        Assert.That(discovered.Select(test => test.Target?.Name), Is.EquivalentTo(new[] { "web", "other" }));

        var selection = await HostTestFilters.ExcludeAsync(
            OffTargetResults.Config,
            [],
            null,
            discovered,
            _ => { },
            CancellationToken.None
        );

        Assert.That(
            selection.Results.Select(result => (result.TargetId, result.Skip!.Cause)),
            Is.EquivalentTo(new[] { ("web", "fixme"), ("other", "fixme") })
        );
        Assert.That(
            selection.Results.Select(result => result.Id),
            Is.EquivalentTo(
                new[]
                {
                    AttemptReport.ResultId(
                        typeof(FixmeTargetFixture).FullName!,
                        nameof(FixmeTargetFixture.Not_ready),
                        "web"
                    ),
                    AttemptReport.ResultId(
                        typeof(FixmeTargetFixture).FullName!,
                        nameof(FixmeTargetFixture.Not_ready),
                        "other"
                    ),
                }
            )
        );

        await HostTestFilters.WriteReportAsync(
            OffTargetResults.Config,
            selection,
            CancellationToken.None,
            OffTargetResults.Of(typeof(FixmeTargetFixture))
        );
        var report = JsonNode.Parse(File.ReadAllText(OffTargetResults.ReportOf(typeof(FixmeTargetFixture))))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        var rows = report["run"]!["results"]!
            .AsArray()
            .Select(result => ((string?)result!["targetId"], (string?)result!["id"]))
            .ToList();
        Assert.That(rows.Select(row => row.Item1), Is.EquivalentTo(new[] { "web", "other" }));
        Assert.That(rows.Select(row => row.Item2).Distinct().Count(), Is.EqualTo(2));
    }

    [Test]
    public async Task Places_a_test_as_running_when_any_instance_on_the_target_runs_it()
    {
        var discovered = await Placed(typeof(PlatformArgumentFixture));

        Assert.That(
            discovered.Select(test => (test.Target?.Name, test.OffTarget?.Reason)),
            Is.EqualTo(new (string?, string?)[] { ("web", null) })
        );
    }

    private static Task<IReadOnlyList<DiscoveredTest>> Placed(Type fixture) =>
        E2EFixture.PlaceAsync(
            E2E.NUnit.RunSelection.Discover([fixture], fixture.Assembly, includeExplicit: true),
            OffTargetResults.Config
        );

    private static void AssertReportedOnSecondTarget(string test, string cause)
    {
        var report = JsonNode.Parse(File.ReadAllText(OffTargetResults.ReportOf(typeof(SecondTargetFixture))))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        var result = report["run"]!["results"]!
            .AsArray()
            .Single(each => ((string)each!["titlePath"]!.AsArray()[^1]!).EndsWith(test, StringComparison.Ordinal))!;
        Assert.That((string?)result["targetId"], Is.EqualTo("other"));
        Assert.That((string?)result["skip"]!["cause"], Is.EqualTo(cause));
    }

    [Test]
    public void Refuses_a_serial_member_that_sets_targets()
    {
        var member = typeof(OverridingSerialFixture).GetMethod(nameof(OverridingSerialFixture.Serial_overrides))!;

        // What the adapter asks of a later member, which starts no session of its own.
        var refused = Assert.Throws<ConfigurationException>(() =>
            new OverridingSerialFixture().TargetOptionsOf(member)
        );
        Assert.That(refused!.Message, Does.Contain("cannot be overridden inside a serial group"));
    }
}
