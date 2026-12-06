// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.SinceLastRun.SinceLastRunKit;

namespace E2E.Tests.SinceLastRun;

/// <summary>Upstream's <c>describe('where git cannot record')</c> inside <c>describe('measureSinceLastRun')</c> (<c>tests/unit/since-last-run.test.ts</c>).</summary>
public sealed class MeasureSinceLastRunWhereGitCannotRecordTests : TempDirTests
{
    [Fact]
    public async Task Is_SINCE_LAST_RUN_UNAVAILABLE_outside_a_git_repository()
    {
        // A directory outside any repository, as upstream's `mkdtempSync(path.join(realpathSync(os.tmpdir()), 'e2e-no-git-'))`.
        var dir = Directory.CreateTempSubdirectory("e2e-no-git-").FullName;
        try
        {
            var error = await Assert.ThrowsAsync<ConfigurationException>(() => MeasureAsync(dir));
            Assert.Equal("SINCE_LAST_RUN_UNAVAILABLE", error.Code);
            Assert.StartsWith(
                "--since-last-run could not record the working tree in a git repository: git rev-parse: not a git repository",
                error.Message,
                StringComparison.Ordinal
            );
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Says_what_git_refused_inside_a_repository_past_a_warning_it_wrote_first_and_that_it_ran_out_of_time()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        Directory.CreateDirectory(Path.Combine(dir, "nested"));
        // A nested repository with no commit is one thing `git add` refuses; the line-ending warning for `file.txt` comes before it.
        GitRepo.RunGit(Path.Combine(dir, "nested"), "init", "--quiet");
        GitRepo.RunGit(dir, "config", "core.autocrlf", "true");
        File.WriteAllText(Path.Combine(dir, "file.txt"), "two\n");
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => MeasureAsync(dir));
        Assert.Equal("SINCE_LAST_RUN_UNAVAILABLE", refused.Code);
        Assert.StartsWith(
            "--since-last-run could not record the working tree in a git repository: git add: 'nested/' does not have a commit checked out",
            refused.Message,
            StringComparison.Ordinal
        );
        GitRepo.RunGit(dir, "config", "--unset", "core.autocrlf");
        Directory.Delete(Path.Combine(dir, "nested"), recursive: true);
        var late = await Assert.ThrowsAsync<ConfigurationException>(() => MeasureAsync(dir, budget: TimeSpan.Zero));
        Assert.Equal("SINCE_LAST_RUN_UNAVAILABLE", late.Code);
        Assert.Contains("git did not answer within", late.Message, StringComparison.Ordinal);
    }

    // Partial: upstream rejects with INTERRUPTED and the message `interrupted while recording the working tree for --since-last-run`; the port
    // surfaces a caller's cancel as a cancellation (`Git.WithGitBudgetAsync`, as `Changes.FindChangesAsync` does), which carries no code.
    [Fact]
    public async Task Partial_Is_INTERRUPTED_once_the_run_is()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        using var controller = new CancellationTokenSource();
        await controller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MeasureAsync(dir, controller.Token));
    }
}
