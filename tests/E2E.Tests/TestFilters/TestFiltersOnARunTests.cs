// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.Select;
using Filters = E2E.TestFilters;

namespace E2E.Tests.TestFilters;

/// <summary>
/// Upstream: packages/e2e/tests/integration/test-filters.test.ts, describe('test filters on a run'). .NET-only shape: the port has no collector or
/// runner, so this <c>it</c> runs through <see cref="Runner.RunDiscoveredAsync"/>, the framework host's selection and run, with the tests a
/// framework discovers and the repeat count its repeat attribute gives each one. Run errors and <c>exitCode</c> are read from the run's outcome,
/// and the rows from its report (upstream reads <c>report.json</c>).
/// </summary>
public sealed class TestFiltersOnARunTests
{
    private sealed class KeepOnly(string name, string keep) : ITestFilter
    {
        public string Name => name;

        public Task<TestFilterResult> FilterAsync(
            IReadOnlyList<TestFilterCandidate> tests,
            TestFilterContext context
        ) =>
            Task.FromResult(
                new TestFilterResult
                {
                    Exclude = tests
                        .Where(test => test.TitlePath[^1] != keep)
                        .ToDictionary(test => test.Id, test => $"the diff misses {test.TitlePath[^1]}"),
                }
            );
    }

    private static DiscoveredTest Test(string title, int repeat = 1) =>
        new(
            $"E2E.Tests.TestFilters.FilterRepeatTests.{title}",
            "E2E.Tests.TestFilters",
            "FilterRepeatTests",
            title,
            [],
            Repeat: repeat
        );

    private const string TagValue = "synthetic-tag-value";

    private sealed class Recording(string keep) : ITestFilter
    {
        public List<IReadOnlyList<TestFilterCandidate>> Calls { get; } = [];

        public string Name => "areas";

        public Task<TestFilterResult> FilterAsync(IReadOnlyList<TestFilterCandidate> tests, TestFilterContext context)
        {
            Calls.Add(tests);
            return new KeepOnly(Name, keep).FilterAsync(tests, context);
        }
    }

    // Upstream lists with `tags: [value]`; the port's runner takes no tag filter, so the selection is made as it makes one.
    private static (Recording Filter, Selection Selection) SelectByTag(params (string Name, string Value)[] secrets)
    {
        var tagged = new DiscoveredTest(
            "E2E.Tests.TestFilters.TaggedTests.alpha",
            "E2E.Tests.TestFilters",
            "TaggedTests",
            "alpha",
            ["smoke", TagValue]
        );
        var filter = new Recording("alpha");
        var selection = Selector.Select(
            HostTestFilters.Collect([tagged], [], secrets, out _),
            SelectKit.ConfigOf() with
            {
                AllSecrets = secrets,
            },
            new SelectionFilters { Tags = [TagValue] }
        );
        return (filter, selection);
    }

    [Fact]
    public async Task Passes_masked_tags_to_a_change_filter_after_selecting_by_the_original_tag()
    {
        var (filter, selection) = SelectByTag(("probe", TagValue));
        await filter.FilterAsync(Filters.FilterCandidates(selection), null!);
        Assert.Equal(["smoke", "<secret:probe>"], filter.Calls[0][0].Tags);
        Assert.Equal(Disposition.Run, selection.Pairs[0].Disposition);
    }

    [Fact]
    public async Task Checks_even_a_known_marker_for_a_second_secret_before_passing_tags_to_a_filter()
    {
        var (filter, selection) = SelectByTag(
            ("qa,prod", TagValue),
            ("qa%2Cprod", "another-synthetic-value"),
            ("other", "qa%2Cprod")
        );
        await filter.FilterAsync(Filters.FilterCandidates(selection), null!);
        Assert.Equal(["smoke", "…"], filter.Calls[0][0].Tags);
        Assert.Equal(["smoke", "…"], selection.Pairs[0].Test.Tags);
    }

    [Fact]
    public async Task Repeats_only_what_the_filters_kept_after_they_decided_and_records_a_left_out_test_once()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-filter-repeat-").FullName;
        try
        {
            GitRepo.InitRepo(dir);
            GitRepo.CommitFiles(dir, new Dictionary<string, string> { ["src/app.ts"] = "one\n" }, "base");
            GitRepo.RunGit(dir, "checkout", "--quiet", "-b", "feature");
            GitRepo.CommitFiles(dir, new Dictionary<string, string> { ["src/app.ts"] = "two\n" }, "feature");
            var root = Directory.ResolveLinkTarget(dir, true)?.FullName ?? dir;
            var config = E2EConfig.Parse("{}", root, _ => null);
            DiscoveredTest[] discovered = [Test("alpha", repeat: 3), Test("beta"), Test("gamma")];

            var outcome = await Runner.RunDiscoveredAsync(
                config,
                discovered,
                _ => Task.CompletedTask,
                filters: [new KeepOnly("areas", "alpha")],
                changedSince: "main"
            );

            Assert.Empty(outcome.Report.Run.Errors);
            Assert.Equal(0, outcome.ExitCode);
            List<(int Repeat, bool Selected, string? Filter)> Rows(string title) =>
                [
                    .. outcome
                        .Report.Run.Results.Where(result => result.TitlePath is [.., var last] && last == title)
                        .Select(result => (result.Repeat, result.Selected, result.Skip?.Filter)),
                ];
            Assert.Equal([(0, true, (string?)null), (1, true, null), (2, true, null)], Rows("alpha"));
            Assert.Equal([(0, false, "areas")], Rows("beta"));
            Assert.Equal([(0, false, "areas")], Rows("gamma"));
        }
        finally
        {
            GitRepo.RemoveRepo(dir);
        }
    }
}
