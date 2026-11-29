// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Changes;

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
        Assert.Equal(
            notices,
            heard.OfType<NoticeEvent>().Where(notice => notice.Target == "filter").Select(notice => notice.Message)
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

    // .NET-only: upstream has no `it` for focusedTests narrowing.
    [Fact]
    public void A_nested_only_narrows_a_focused_fixture_to_the_innermost_marker()
    {
        static DiscoveredTest Make(string key, params string[] markers) =>
            new(key, "N", "T", key, [], OnlyMarkers: markers);

        var focused = HostTestFilters.FocusedTests(
            [
                Make("outerOnly", "type:Outer"),
                Make("innerOnly", "type:Outer", "innerOnly"),
                Make("unmarked"),
                Make("nestedFixture", "type:Outer", "type:Outer+Inner"),
            ]
        );

        // Outer is narrowed by what is marked inside it, so only the innermost markers stay focused.
        Assert.Equal([false, true, false, true], focused);
    }

    [Fact]
    public void A_focused_fixture_without_a_nested_marker_focuses_all_its_tests()
    {
        var focused = HostTestFilters.FocusedTests(
            [new("a", "N", "T", "a", [], OnlyMarkers: ["type:T"]), new("b", "N", "T", "b", [], OnlyMarkers: ["type:T"])]
        );

        Assert.Equal([true, true], focused);
    }
}
