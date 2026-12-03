// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Tests.Helpers;
using E2E.Reports;

namespace E2E.Cli.Tests.Cli;

/// <summary>
/// Upstream's <c>describe('e2e explore without a config')</c> of <c>tests/unit/cli.test.ts</c>. The init wizard is a fake that
/// records what it was asked, and the terminal is the command's <c>interactive</c> flag.
/// </summary>
[Collection(ExploreEnvironment.Name)]
public sealed class E2eExploreWithoutAConfigTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-cli-explore-init-").FullName;

    public E2eExploreWithoutAConfigTests()
    {
        // The .git directory stops config discovery here, whatever the temp directory's parents hold.
        Directory.CreateDirectory(Path.Combine(_dir, ".git"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static InitRunOutcome Outcome(int exitCode, bool ready) =>
        new(exitCode, InitResult.Scaffolded, false, false, "web", "vercel", true, true, Ready: ready);

    private static FakeExplore Fake() =>
        new(
            [],
            new ExploreOutcome(
                RunStatus.Passed,
                0,
                null,
                new ReportExplore(
                    "Explore the app and find bugs",
                    new ExploreBudgets(4, TimeSpan.FromMinutes(5)),
                    ReportExploreEnded.Finished,
                    [],
                    []
                )
            )
        );

    private async Task<(int Code, string Stderr)> InvokeAsync(
        bool terminal,
        Func<string, IReadOnlyList<string>, CancellationToken, Task<InitRunOutcome>> init,
        params string[] args
    ) => await InvokeAsync(Explore.ExploreAsync, terminal, init, args);

    private async Task<(int Code, string Stderr)> InvokeAsync(
        Func<ExploreOptions, CancellationToken, Task<ExploreOutcome>> explore,
        bool terminal,
        Func<string, IReadOnlyList<string>, CancellationToken, Task<InitRunOutcome>> init,
        params string[] args
    )
    {
        using var stdout = new LineFeedWriter();
        using var stderr = new LineFeedWriter();
        var code = await ExploreCommand.RunAsync(
            args,
            stdout,
            stderr,
            terminal,
            explore,
            CancellationToken.None,
            _dir,
            init
        );
        return (code, stderr.ToString());
    }

    [Fact]
    public async Task Runs_the_init_wizard_in_a_terminal_and_stops_when_steps_are_left_to_do_by_hand()
    {
        var calls = new List<(string Root, string[] ContinueWith)>();
        var (code, stderr) = await InvokeAsync(
            true,
            (root, continueWith, _) =>
            {
                calls.Add((root, [.. continueWith]));
                return Task.FromResult(Outcome(0, ready: false));
            },
            "Check the cart",
            "--max-steps",
            "4"
        );

        var call = Assert.Single(calls);
        Assert.Equal(_dir, call.Root);
        Assert.Equal(["e2e", "explore", "Check the cart", "--max-steps", "4"], call.ContinueWith);
        Assert.DoesNotContain("CONFIG_NOT_FOUND", stderr, StringComparison.Ordinal);
        Assert.Equal(0, code);
    }

    [Fact]
    public async Task Carries_the_exit_code_of_an_init_that_could_not_scaffold()
    {
        var (code, stderr) = await InvokeAsync(true, (_, _, _) => Task.FromResult(Outcome(2, ready: false)));

        Assert.Equal(2, code);
        Assert.DoesNotContain("CONFIG_NOT_FOUND", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Goes_on_to_explore_once_init_is_ready()
    {
        var calls = 0;
        var fake = Fake();
        var (code, stderr) = await InvokeAsync(
            fake.RunAsync,
            true,
            (root, _, _) =>
            {
                calls++;
                File.WriteAllText(Path.Combine(root, E2EConfig.FileName), "{}");
                return Task.FromResult(Outcome(0, ready: true));
            }
        );

        Assert.Equal(1, calls);
        Assert.Equal(0, code);
        Assert.NotNull(fake.Options);
        Assert.DoesNotContain("CONFIG_NOT_FOUND", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_CONFIG_NOT_FOUND_without_a_terminal_and_with_config()
    {
        var calls = 0;
        Task<InitRunOutcome> Init(string root, IReadOnlyList<string> continueWith, CancellationToken token)
        {
            calls++;
            return Task.FromResult(Outcome(0, ready: false));
        }

        var (code, stderr) = await InvokeAsync(false, Init);
        Assert.Contains("CONFIG_NOT_FOUND", stderr, StringComparison.Ordinal);
        Assert.Equal(2, code);
        Assert.Equal(0, calls);

        (_, stderr) = await InvokeAsync(true, Init, "--config", "missing.config.json");
        Assert.Contains("CONFIG_NOT_FOUND", stderr, StringComparison.Ordinal);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Leaves_a_project_with_a_config_alone()
    {
        File.WriteAllText(Path.Combine(_dir, E2EConfig.FileName), "{}");
        var calls = 0;
        await InvokeAsync(
            true,
            (_, _, _) =>
            {
                calls++;
                return Task.FromResult(Outcome(0, ready: false));
            }
        );

        Assert.Equal(0, calls);
    }
}
