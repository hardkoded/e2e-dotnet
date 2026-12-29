// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.NUnit.Tests.SkipAfterFailure;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.RunSelection;

/// <summary>A fixture for discovery: its test never runs, so no engine starts.</summary>
[Category("Checkout")]
public sealed class DiscoveredFixture : E2ETest
{
    [Test]
    [Category("Slow")]
    [Ignore("only found by reflection")]
    public void Is_found_by_reflection() { }

    [Test]
    [Retry(3)]
    [Ignore("only found by reflection")]
    [SlopwatchSuppress("SW001", "A fixture for discovery: reflection reads it, and it must never run")]
    public void Is_retried_twice() { }

    [Test]
    [Repeat(3)]
    [Ignore("only found by reflection")]
    [SlopwatchSuppress("SW001", "A fixture for discovery: reflection reads it, and it must never run")]
    public void Is_repeated_three_times() { }
}

/// <summary>The test a nested run starts, which the filters left out.</summary>
[Explicit("Run by RunSelectionTests")]
public sealed class LeftOutFixture : E2ETest
{
    [Test]
    public void Is_left_out() => Assert.Fail("A test the filters left out must not run.");

    public static bool DerivedSetUpRan;

    // NUnit runs a base [SetUp] first, so a left-out test ends before this.
    [SetUp]
    public void RecordDerivedSetUp() => DerivedSetUpRan = true;
}

/// <summary>A generic fixture: discovery finds it open, and NUnit runs it closed.</summary>
[Explicit("Run by RunSelectionTests")]
[TestFixture(typeof(int))]
public sealed class LeftOutGenericFixture<T> : E2ETest
{
    public static string? ReportedFile;

    [Test]
    public void Is_left_out_of_a_generic_class() => Assert.Fail("A test the filters left out must not run.");

    [Test]
    public void Is_reported_by_its_generic_class() => ReportedFile = TestFile;
}

/// <summary>
/// .NET-only (upstream collects tests by running test files): finding the tests of an assembly by reflection, and the test that skips itself
/// when the filters left it out.
/// </summary>
public sealed class RunSelectionTests
{
    [Test]
    public void Finds_the_tests_of_the_assembly_with_their_categories_and_skip_reason()
    {
        var found = E2E
            .NUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Single(test =>
                test.Key == $"{typeof(DiscoveredFixture).FullName}.{nameof(DiscoveredFixture.Is_found_by_reflection)}"
            );

        Assert.That(found.Namespace, Is.EqualTo("E2E.NUnit.Tests.RunSelection"));
        Assert.That(found.TypeName, Is.EqualTo(nameof(DiscoveredFixture)));
        Assert.That(found.Tags, Is.EquivalentTo(new[] { "Checkout", "Slow" }));
        Assert.That(found.SkipReason, Is.EqualTo("only found by reflection"));
    }

    [Test]
    public void Finds_the_line_that_declares_a_test()
    {
        var found = E2E
            .NUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Single(test =>
                test.Key == $"{typeof(DiscoveredFixture).FullName}.{nameof(DiscoveredFixture.Is_found_by_reflection)}"
            );

        var lines = File.ReadAllLines(found.Source!.File);
        var signature = Array.FindIndex(lines, line => line.Contains("void Is_found_by_reflection()"));
        // NUnit's [Test] records no line, so it is the first line of the body, from the symbols.
        Assert.That(found.Source.Line, Is.EqualTo(signature + 1));
    }

    [Test]
    public void Finds_how_often_a_test_is_retried()
    {
        var found = E2E
            .NUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Where(test => test.TypeName == nameof(DiscoveredFixture))
            .ToDictionary(test => test.Title, test => test.Retries);

        Assert.That(found[nameof(DiscoveredFixture.Is_retried_twice)], Is.EqualTo(2));
        Assert.That(found[nameof(DiscoveredFixture.Is_found_by_reflection)], Is.Zero);
    }

    [Test]
    public void Finds_how_often_a_test_is_repeated()
    {
        var found = E2E
            .NUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly)
            .Where(test => test.TypeName == nameof(DiscoveredFixture))
            .ToDictionary(test => test.Title, test => test.Repeat);

        Assert.That(found[nameof(DiscoveredFixture.Is_repeated_three_times)], Is.EqualTo(3));
        Assert.That(found[nameof(DiscoveredFixture.Is_found_by_reflection)], Is.EqualTo(1));
    }

    [Test]
    public void Skips_an_explicit_fixture_when_looking_for_tests()
    {
        var found = E2E.NUnit.RunSelection.Discover(typeof(RunSelectionTests).Assembly);

        Assert.That(found.Select(test => test.TypeName), Does.Not.Contain(nameof(LeftOutFixture)));
    }

    [Test]
    public void Keeps_what_one_run_fixture_left_out_when_another_adds_its_own()
    {
        E2E.NUnit.RunSelection.Set(new Dictionary<string, string> { [$"{typeof(LeftOutFixture).FullName}.A"] = "one" });
        try
        {
            E2E.NUnit.RunSelection.Add(
                new Dictionary<string, string> { [$"{typeof(LeftOutFixture).FullName}.B"] = "two" }
            );

            Assert.That(E2E.NUnit.RunSelection.ReasonFor(typeof(LeftOutFixture), "A", () => "web"), Is.EqualTo("one"));
            Assert.That(E2E.NUnit.RunSelection.ReasonFor(typeof(LeftOutFixture), "B", () => "web"), Is.EqualTo("two"));
        }
        finally
        {
            E2E.NUnit.RunSelection.Set(new Dictionary<string, string>());
        }
    }

    [Test]
    public void Ignores_a_test_the_filters_left_out_with_their_reason_and_never_starts_it()
    {
        E2E.NUnit.RunSelection.Set(
            new Dictionary<string, string>
            {
                [$"{typeof(LeftOutFixture).FullName}.{nameof(LeftOutFixture.Is_left_out)}"] = "login.cs did not change",
            }
        );
        try
        {
            var result = NestedRun.Run(nameof(LeftOutFixture.Is_left_out));

            Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Skipped));
            Assert.That(result.Message, Does.EndWith("login.cs did not change"));
            Assert.That(LeftOutFixture.DerivedSetUpRan, Is.False);
        }
        finally
        {
            E2E.NUnit.RunSelection.Set(new Dictionary<string, string>());
        }
    }

    [Test]
    public void Keys_a_test_of_a_generic_class_as_discovery_finds_it()
    {
        var found = E2E.NUnit.RunSelection.Discover(
            [typeof(LeftOutGenericFixture<>)],
            typeof(RunSelectionTests).Assembly,
            includeExplicit: true
        );
        var leftOut = found.Single(test =>
            test.Title == nameof(LeftOutGenericFixture<>.Is_left_out_of_a_generic_class)
        );
        E2E.NUnit.RunSelection.Set(new Dictionary<string, string> { [leftOut.Key] = "login.cs did not change" });
        try
        {
            var skipped = NestedRun.Run(nameof(LeftOutGenericFixture<>.Is_left_out_of_a_generic_class));
            var reported = NestedRun.Run(nameof(LeftOutGenericFixture<>.Is_reported_by_its_generic_class));

            Assert.That(skipped.ResultState.Status, Is.EqualTo(TestStatus.Skipped), skipped.Message);
            Assert.That(reported.ResultState.Status, Is.EqualTo(TestStatus.Passed), reported.Message);
            Assert.That(
                LeftOutGenericFixture<int>.ReportedFile,
                Is.EqualTo(leftOut.Namespace + "." + leftOut.TypeName)
            );
        }
        finally
        {
            E2E.NUnit.RunSelection.Set(new Dictionary<string, string>());
        }
    }

    [Test]
    public void Titles_the_setup_test_of_a_generic_class_as_NUnit_does()
    {
        var reported = NestedRun.Run(nameof(LeftOutGenericFixture<>.Is_reported_by_its_generic_class));

        Assert.That(
            E2E.NUnit.RunSelection.FixtureNameOf(typeof(LeftOutGenericFixture<int>))
                + "."
                + nameof(LeftOutGenericFixture<>.Is_reported_by_its_generic_class),
            Is.EqualTo(reported.FullName)
        );
    }

    [Test]
    public void Keeps_apart_the_serial_groups_of_the_types_a_generic_class_is_closed_with()
    {
        var file = E2EFixture.TestFileOf(typeof(LeftOutGenericFixture<int>))!;

        Assert.That(E2EFixture.TestFileOf(typeof(LeftOutGenericFixture<string>)), Is.EqualTo(file));
        Assert.That(
            AttemptReport.SerialIdOf(file, E2EFixture.TypeArgumentsOf(typeof(LeftOutGenericFixture<int>))),
            Is.Not.EqualTo(
                AttemptReport.SerialIdOf(file, E2EFixture.TypeArgumentsOf(typeof(LeftOutGenericFixture<string>)))
            )
        );
    }

    private sealed class LeaveEverythingOut(string root) : E2ERunFixture
    {
        private sealed class All : ITestFilter
        {
            public string Name => "all";

            public Task<TestFilterResult> FilterAsync(
                IReadOnlyList<TestFilterCandidate> tests,
                TestFilterContext context
            ) =>
                Task.FromResult(
                    new TestFilterResult { Exclude = tests.ToDictionary(test => test.Id, _ => "left out") }
                );
        }

        protected override IReadOnlyList<ITestFilter> Filters => [new All()];

        protected override string? ChangedSince => "main";

        protected override E2EConfig Config => E2EConfig.Parse("{}", root, _ => null);
    }

    [Test]
    public async Task Never_filters_a_run_that_opens_a_session_on_a_named_test()
    {
        var dir = FilteredRealModelTests.FeatureRepo();
        try
        {
            var fixture = new LeaveEverythingOut(dir);
            var key = typeof(ControlInventory.Agent.ControlInventoryTests);

            // The control: without a session request the filter leaves the test out.
            await fixture.SelectTestsAsync();
            Assert.That(
                E2E.NUnit.RunSelection.ReasonFor(
                    key,
                    nameof(
                        ControlInventory
                            .Agent
                            .ControlInventoryTests
                            .Check_picks_a_radio_the_pick_replaces_with_its_summary
                    ),
                    () => "web"
                ),
                Is.EqualTo("left out")
            );

            E2E.NUnit.RunSelection.Set(new Dictionary<string, string>());
            using (SessionHandover.Begin("any test"))
            {
                await fixture.SelectTestsAsync();
            }

            Assert.That(
                E2E.NUnit.RunSelection.ReasonFor(
                    key,
                    nameof(
                        ControlInventory
                            .Agent
                            .ControlInventoryTests
                            .Check_picks_a_radio_the_pick_replaces_with_its_summary
                    ),
                    () => "web"
                ),
                Is.Null
            );
        }
        finally
        {
            E2E.NUnit.RunSelection.Set(new Dictionary<string, string>());
            FilteredRealModelTests.RemoveRepo(dir);
        }
    }
}
