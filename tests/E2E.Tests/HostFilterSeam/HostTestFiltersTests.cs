// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Reports;
using E2E.Tests.Changes;
using Wire = E2E.Reports;

namespace E2E.Tests.HostFilterSeam;

/// <summary>
/// .NET-only (upstream collects tests by running test files and has no reflection discovery): the seam that hands the tests an adapter
/// found by reflection to the test filters, and returns the ones they left out.
/// </summary>
[Collection(ProcessPathCollection.Name)]
public sealed class HostTestFiltersTests : IDisposable
{
    private readonly List<string> _dirs = [];

    public void Dispose()
    {
        foreach (var dir in _dirs)
        {
            GitRepo.RemoveRepo(dir);
        }
    }

    private sealed class NamedFilter(
        Func<IReadOnlyList<TestFilterCandidate>, TestFilterContext, TestFilterResult> judge
    ) : ITestFilter
    {
        public string Name => "changed-files";

        public Task<TestFilterResult> FilterAsync(
            IReadOnlyList<TestFilterCandidate> tests,
            TestFilterContext context
        ) => Task.FromResult(judge(tests, context));
    }

    /// <summary>A filter that keeps the tests whose file changed and leaves out the rest.</summary>
    private static NamedFilter ByChangedFile() =>
        new(
            (tests, context) =>
                new TestFilterResult
                {
                    Exclude = tests
                        .Where(test => !context.Changes.Files.Contains(test.File))
                        .ToDictionary(test => test.Id, test => $"{test.File} did not change"),
                }
        );

    private (string Dir, E2EConfig Config) Repo()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-host-filters-").FullName;
        _dirs.Add(dir);
        GitRepo.InitRepo(dir);
        GitRepo.CommitFiles(
            dir,
            new Dictionary<string, string>
            {
                ["tests/Cart/CartTests.cs"] = "a\n",
                ["tests/Login/LoginTests.cs"] = "a\n",
            },
            "base"
        );
        GitRepo.RunGit(dir, "checkout", "--quiet", "-b", "feature");
        GitRepo.CommitFiles(dir, new Dictionary<string, string> { ["tests/Cart/CartTests.cs"] = "b\n" }, "feature");
        return (dir, E2EConfig.Parse("{}", Directory.ResolveLinkTarget(dir, true)?.FullName ?? dir, _ => null));
    }

    [Fact]
    public void Takes_the_base_ref_from_the_host_else_from_E2E_CHANGED_SINCE()
    {
        Assert.Equal("origin/main", E2E.HostTestFilters.ResolveChangedSince("origin/main", _ => "other"));
        Assert.Equal(
            "other",
            E2E.HostTestFilters.ResolveChangedSince(null, name => name == "E2E_CHANGED_SINCE" ? "other" : null)
        );
        Assert.Equal("other", E2E.HostTestFilters.ResolveChangedSince(" ", _ => "other"));
        Assert.Null(E2E.HostTestFilters.ResolveChangedSince(null, _ => ""));
    }

    // .NET-only: the variable and the fixture property stand in for upstream's `--since-last-run` flag.
    [Fact]
    public void Takes_since_last_run_from_the_host_else_from_E2E_SINCE_LAST_RUN()
    {
        Assert.True(E2E.HostTestFilters.ResolveSinceLastRun(true, _ => null));
        Assert.True(E2E.HostTestFilters.ResolveSinceLastRun(false, name => name == "E2E_SINCE_LAST_RUN" ? "1" : null));
        Assert.True(E2E.HostTestFilters.ResolveSinceLastRun(false, _ => " TRUE "));
        Assert.False(E2E.HostTestFilters.ResolveSinceLastRun(false, _ => "0"));
        Assert.False(E2E.HostTestFilters.ResolveSinceLastRun(false, _ => null));
    }

    // .NET-only: the host seam over `filterSinceLastRun` and `recordSinceLastRun`, which upstream's integration test runs through the runner.
    [Fact]
    public async Task Leaves_out_the_tests_that_passed_against_the_working_tree_and_runs_them_again_once_a_file_changes()
    {
        var (dir, config) = Repo();
        DiscoveredTest[] discovered =
        [
            Found("App.Tests.Cart", "CartTests", "Adds_an_item"),
            Found("App.Tests.Login", "LoginTests", "Signs_in"),
        ];
        var notices = new List<string>();
        var first = await E2E.HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            discovered,
            notices.Add,
            CancellationToken.None,
            sinceLastRun: true
        );
        Assert.Empty(first.Excluded);
        Assert.Null(first.Changes);
        Assert.NotNull(first.SinceLastRun);
        Assert.Equal(["--since-last-run: no run has recorded the working tree yet, so every test runs"], notices);

        // Both passed: the report settles them against the tree the run measured.
        var report = new Wire.Report
        {
            Run = new Wire.ReportRun
            {
                Results =
                [
                    .. first.Pairs!.Select(pair => new Wire.ReportResult
                    {
                        TestId = pair.Test.Id,
                        TitlePath = [pair.Test.Id],
                        File = pair.Test.File,
                        TargetId = pair.Target.Name,
                        Agent = pair.Agent,
                        Selected = true,
                        Status = Wire.ResultStatus.Passed,
                    }),
                ],
            },
        };
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            OutputLayout.Of(config.Output).SinceLastRun,
            first.SinceLastRun,
            report,
            first.CollectedIds!,
            new RunOwes(first.Pairs!, new HashSet<string>())
        );

        notices.Clear();
        var second = await E2E.HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            discovered,
            notices.Add,
            CancellationToken.None,
            sinceLastRun: true
        );
        Assert.Equal(
            ["App.Tests.Cart.CartTests.Adds_an_item", "App.Tests.Login.LoginTests.Signs_in"],
            [.. second.Excluded.Keys.Order()]
        );
        Assert.All(second.Excluded.Values, reason =>
            Assert.Equal("no file changed since the test last passed", reason)
        );
        Assert.Equal(["since-last-run: left out all 2 tests"], notices);
        Assert.Equal([new ReportFilter("since-last-run", 2, 2)], second.Filters);
        Assert.Null(second.Changes);

        // Any change runs every test again: the record does not say which tests a file reaches.
        await File.WriteAllTextAsync(Path.Combine(dir, "tests", "Cart", "CartTests.cs"), "changed\n");
        notices.Clear();
        var third = await E2E.HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            discovered,
            notices.Add,
            CancellationToken.None,
            sinceLastRun: true
        );
        Assert.Empty(third.Excluded);
        Assert.Equal(
            ["--since-last-run: no selected test has passed against the working tree as it is, so they all run"],
            notices
        );
    }

    // .NET-only: the host seam over upstream's `refuses both ways of naming the change at once, before anything runs`.
    [Fact]
    public async Task Refuses_since_last_run_beside_a_base_ref_before_anything_runs()
    {
        var (_, config) = Repo();
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            E2E.HostTestFilters.ExcludeAsync(
                config,
                [],
                "main",
                [Found("App.Tests.Cart", "CartTests")],
                _ => { },
                CancellationToken.None,
                sinceLastRun: true
            )
        );
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.False(File.Exists(OutputLayout.Of(config.Output).SinceLastRun));
    }

    [Fact]
    public void Finds_the_file_of_a_test_class_by_its_namespace_layout()
    {
        string[] files = ["tests/Cart/CartTests.cs", "tests/Login/CartTests.cs", "Other/Foo.cs"];
        Assert.Equal(
            "tests/Cart/CartTests.cs",
            E2E.HostTestFilters.FileOf(Found("App.Tests.Cart", "CartTests"), files)
        );
        Assert.Equal(
            "tests/Login/CartTests.cs",
            E2E.HostTestFilters.FileOf(Found("App.Tests.Login", "CartTests"), files)
        );
        Assert.Equal("Other/Foo.cs", E2E.HostTestFilters.FileOf(Found("App.Missing", "Foo+Inner"), files));
        Assert.Equal("App/Tests/Gone.cs", E2E.HostTestFilters.FileOf(Found("App.Tests", "Gone"), files));
    }

    [Fact]
    public async Task Leaves_out_the_tests_of_files_the_change_did_not_touch_and_gives_the_reason()
    {
        var (dir, config) = Repo();
        var notices = new List<string>();
        var selection = await E2E.HostTestFilters.ExcludeAsync(
            config,
            [ByChangedFile()],
            "main",
            [Found("App.Tests.Cart", "CartTests", "Adds_an_item"), Found("App.Tests.Login", "LoginTests", "Signs_in")],
            notices.Add,
            CancellationToken.None
        );
        var left = Assert.Single(selection.Excluded);
        Assert.Equal("App.Tests.Login.LoginTests.Signs_in", left.Key);
        Assert.Equal("tests/Login/LoginTests.cs did not change", left.Value);
        var result = Assert.Single(selection.Results);
        Assert.Equal(ResultStatus.Skipped, result.Status);
        Assert.False(result.Selected);
        Assert.Equal(
            new ReportSkip("filtered", "tests/Login/LoginTests.cs did not change", "changed-files"),
            result.Skip
        );
        Assert.Equal(new ReportChanges(selection.Changes!.Base, 1), selection.Changes);
        var record = Assert.Single(selection.Filters);
        Assert.Equal(("changed-files", 2, 1), (record.Name, record.Candidates, record.Excluded));
        Assert.Contains(notices, line => line.StartsWith("judging 1 file changed since ", StringComparison.Ordinal));
        Assert.True(Directory.Exists(dir));
    }

    [Fact]
    public async Task Tells_the_run_each_filters_call_as_a_setup_step_and_each_notice_as_a_filter_notice()
    {
        var (_, config) = Repo();
        var notices = new List<string>();
        var facts = new List<RunEventFact>();
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("test", runEvent =>
            {
                lock (facts)
                {
                    facts.Add(runEvent.Fact);
                }
            }));

        await E2E.HostTestFilters.ExcludeAsync(
            config,
            [ByChangedFile()],
            "main",
            [Found("App.Tests.Cart", "CartTests", "Adds_an_item"), Found("App.Tests.Login", "LoginTests", "Signs_in")],
            notices.Add,
            CancellationToken.None
        );

        List<RunEventFact> heard;
        lock (facts)
        {
            heard = [.. facts];
        }

        var step = new FilterSetupStep("changed-files");
        Assert.Equal(new SetupEvent(step, SetupState.Started), heard.OfType<SetupEvent>().First());
        var finished = heard.OfType<SetupEvent>().Last();
        Assert.Equal((step, SetupState.Finished, null), (finished.Step, finished.State, finished.Outcome));
        Assert.True(heard.IndexOf(finished) > heard.IndexOf(heard.OfType<SetupEvent>().First()));
        // The host hears each line with its filter's name in front; the event carries the name in its source.
        Assert.Equal(
            notices,
            heard
                .OfType<NoticeEvent>()
                .Where(notice => notice.Target == "filter")
                .Select(notice =>
                    E2E.ReportFormat.NoticeLine(new E2E.Reports.RunNotice(notice.Source, notice.Level, notice.Message))
                )
        );
        Assert.Contains(heard.OfType<NoticeEvent>(), notice =>
            notice.Source is FilterNoticeSource { Name: "changed-files" } && notice.Level == NoticeLevel.Info
        );
    }

    [Fact]
    public async Task Leaves_nothing_out_when_the_config_has_no_filter()
    {
        var (_, config) = Repo();
        var notices = new List<string>();
        var selection = await E2E.HostTestFilters.ExcludeAsync(
            config,
            [],
            "main",
            [Found("App.Tests.Login", "LoginTests", "Signs_in")],
            notices.Add,
            CancellationToken.None
        );
        Assert.Empty(selection.Excluded);
        Assert.Empty(selection.Results);
        Assert.Null(selection.Changes);
        Assert.Equal(["warning: --changed-since: the config has no filters, so every test runs"], notices);
    }

    private static DiscoveredTest Found(string ns, string type, string method = "Runs") =>
        new($"{ns}.{type}.{method}", ns, type, method, []);

    // .NET-only: the host seam over `collectSessionProducers` and `applySessionSelection`; upstream's scheduler and registry tests need a collector and a scheduler the port does not have.
    [Fact]
    public async Task Leaves_out_a_setup_test_no_selected_test_consumes_and_keeps_the_one_a_consumer_needs()
    {
        var (_, config) = Repo();
        var notices = new List<string>();
        DiscoveredTest[] discovered =
        [
            Found("App.Tests.Auth", "AuthTests", "Login") with
            {
                Saves = ["user"],
            },
            Found("App.Tests.Auth", "AuthTests", "Admin") with
            {
                Saves = ["admin"],
            },
            Found("App.Tests.Cart", "CartTests", "Adds_an_item") with
            {
                Session = "user",
            },
            Found("App.Tests.Cart", "CartTests", "Views_an_order") with
            {
                Scope = new TestTargetOptions(Sessions: ["user"]),
            },
        ];

        var selection = await E2E.HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            discovered,
            notices.Add,
            CancellationToken.None
        );

        Assert.Equal(["App.Tests.Auth.AuthTests.Admin"], [.. selection.Excluded.Keys]);
        // Upstream drops a setup test from the non-run results, so the left-out setup test has no result.
        Assert.Empty(selection.Results);
    }

    // .NET-only: the host writes the report from the selection, where upstream's runner writes one for every run.
    [Fact]
    public async Task Writes_a_report_when_only_a_setup_test_is_left_out()
    {
        var (_, config) = Repo();
        var results = Directory.CreateTempSubdirectory("e2e-setup-only-").FullName;
        _dirs.Add(results);
        DiscoveredTest[] discovered =
        [
            Found("App.Tests.Auth", "AuthTests", "Login") with
            {
                Saves = ["user"],
                Fixme = true,
                SkipReason = "fixme",
            },
        ];
        var selection = await E2E.HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            discovered,
            _ => { },
            CancellationToken.None
        );

        await E2E.HostTestFilters.WriteReportAsync(
            config,
            selection,
            CancellationToken.None,
            Path.Combine(results, "results")
        );

        Assert.Empty(selection.Results);
        Assert.True(File.Exists(E2E.ReportFile.PathFor(Path.Combine(results, "results"))));
    }

    // .NET-only: the adapters report an off-target test one at a time; upstream's runner drops a setup test from the non-run results.
    [Fact]
    public async Task Gives_an_off_target_setup_test_no_result()
    {
        var (_, config) = Repo();
        var output = Directory.CreateTempSubdirectory("e2e-setup-off-target-").FullName;
        _dirs.Add(output);
        var results = Path.Combine(output, "results");
        var test = Found("App.Tests.Auth", "AuthTests", "Login") with { Saves = ["user"] };

        await E2E.HostTestFilters.ReportOffTargetAsync(
            config,
            test,
            new E2E.OffTargetException(new E2E.SkipInfo("platform", "needs android"), "web", "web"),
            config.Target,
            results,
            CancellationToken.None
        );

        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(E2E.ReportFile.PathFor(results)));
        Assert.Empty(report.RootElement.GetProperty("run").GetProperty("results").EnumerateArray());
    }

    // .NET-only: upstream records its non-run results after an interrupt too (`pendingNonRun`); the in-memory run has no upstream `it`.
    [Fact]
    public async Task A_forced_interrupt_keeps_the_left_out_results_and_adds_none_for_a_setup_test()
    {
        var (_, config) = Repo();
        DiscoveredTest[] discovered =
        [
            Found("App.Tests.Auth", "AuthTests", "Login") with
            {
                Saves = ["user"],
            },
            Found("App.Tests.Cart", "CartTests", "Adds_an_item") with
            {
                Fixme = true,
                SkipReason = "fixme",
            },
            Found("App.Tests.Cart", "CartTests", "Views_an_order"),
        ];
        using var force = new CancellationTokenSource();
        await force.CancelAsync();

        var outcome = await E2E.Runner.RunDiscoveredAsync(
            config,
            discovered,
            _ => Task.CompletedTask,
            forceToken: force.Token
        );

        Assert.Equal(
            [
                ("Adds_an_item", E2E.Reports.ResultStatus.Skipped),
                ("Views_an_order", E2E.Reports.ResultStatus.Interrupted),
            ],
            outcome
                .Report.Run.Results.Select(result => (result.TitlePath[^1].Split('.')[^1], result.Status))
                .OrderBy(result => result.Item1, StringComparer.Ordinal)
        );
    }

    // .NET-only: see above.
    [Fact]
    public async Task Refuses_a_test_that_consumes_a_session_no_setup_test_produces()
    {
        var (_, config) = Repo();
        DiscoveredTest[] discovered =
        [
            Found("App.Tests.Auth", "AuthTests", "Login") with
            {
                Saves = ["user"],
            },
            Found("App.Tests.Cart", "CartTests", "Adds_an_item") with
            {
                Session = "usr",
            },
        ];

        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            E2E.HostTestFilters.ExcludeAsync(config, [], null, discovered, _ => { }, CancellationToken.None)
        );

        Assert.Equal("COLLECTION_ERROR", error.Code);
        Assert.Contains("consumes session \"usr\" but no setup test produces it", error.Message);
        Assert.Contains("did you mean", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    // .NET-only: upstream has no `it` for focusedTests narrowing.
    [Fact]
    public void A_nested_only_narrows_a_focused_fixture_to_the_innermost_marker()
    {
        static DiscoveredTest Make(string key, params string[] markers) =>
            new(key, "N", "T", key, [], OnlyMarkers: markers);

        var focused = HostTestFilters.FocusedTests([
            Make("outerOnly", "type:Outer"),
            Make("innerOnly", "type:Outer", "innerOnly"),
            Make("unmarked"),
            Make("nestedFixture", "type:Outer", "type:Outer+Inner"),
        ]);

        // Outer is narrowed by what is marked inside it, so only the innermost markers stay focused.
        Assert.Equal([false, true, false, true], focused);
    }

    [Fact]
    public void A_focused_fixture_without_a_nested_marker_focuses_all_its_tests()
    {
        var focused = HostTestFilters.FocusedTests([
            new("a", "N", "T", "a", [], OnlyMarkers: ["type:T"]),
            new("b", "N", "T", "b", [], OnlyMarkers: ["type:T"]),
        ]);

        Assert.Equal([true, true], focused);
    }
}
