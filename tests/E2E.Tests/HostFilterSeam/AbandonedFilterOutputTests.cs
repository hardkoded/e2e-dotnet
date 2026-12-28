// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Changes;
using E2E.Tests.RunUserOutput;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.HostFilterSeam;

/// <summary>.NET-only (upstream's process keeps its output claimed until it exits): what an abandoned test filter writes after the run.</summary>
[Collection(nameof(ConsoleCollection))]
public sealed class AbandonedFilterOutputTests
{
    private const string Token = "abandoned-filter-token-7";

    private sealed class LateFilter : ITestFilter
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Written { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Name => "late";

        public async Task<TestFilterResult> FilterAsync(
            IReadOnlyList<TestFilterCandidate> tests,
            TestFilterContext context
        )
        {
            Started.SetResult();
            await Release.Task;
            Console.Write($"late {Token}\n");
            Written.SetResult();
            return new TestFilterResult { Exclude = new Dictionary<string, string>() };
        }
    }

    [Fact]
    public async Task Redacts_what_a_cancelled_filter_writes_after_the_run_is_over()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-abandoned-filter-").FullName;
        var original = Console.Out;
        await using var written = new StringWriter();
        try
        {
            GitRepo.InitRepo(dir);
            GitRepo.CommitFiles(dir, new Dictionary<string, string> { ["tests/Cart/CartTests.cs"] = "a\n" }, "base");
            GitRepo.RunGit(dir, "checkout", "--quiet", "-b", "feature");
            GitRepo.CommitFiles(dir, new Dictionary<string, string> { ["tests/Cart/CartTests.cs"] = "b\n" }, "feature");
            var config = E2EConfig.Parse(
                $$"""{ "secrets": { "apiToken": "{{Token}}" } }""",
                Directory.ResolveLinkTarget(dir, true)?.FullName ?? dir,
                _ => null
            );
            var filter = new LateFilter();
            using var interrupt = new CancellationTokenSource();
            Console.SetOut(written);

            using (HostRun.Begin([new ActingReporter("listening")], config.AllSecrets))
            {
                var excluding = E2E.HostTestFilters.ExcludeAsync(
                    config,
                    [filter],
                    "main",
                    [new("App.Tests.Cart.CartTests.Runs", "App.Tests.Cart", "CartTests", "Runs", [])],
                    _ => { },
                    interrupt.Token
                );
                await filter.Started.Task;
                await interrupt.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => excluding);
            }

            filter.Release.SetResult();
            await filter.Written.Task;

            Assert.Contains("late <secret:apiToken>", written.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(Token, written.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(original);
            GitRepo.RemoveRepo(dir);
        }
    }
}
