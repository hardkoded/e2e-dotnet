// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// The one way the runner asks git a question (upstream's <c>internal/git.ts</c>). Best-effort by design: git may be missing, slow, or
/// outside a repository, and none of that fails a run.
/// </summary>
internal static partial class Git
{
    /// <summary>How long git has to answer.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    /// <summary>A full SHA-1 or SHA-256 object name (upstream's <c>COMMIT_HASH</c>).</summary>
    // Full Git SHA-1 and SHA-256 object IDs are exactly 40 and 64 digits;
    // intermediate lengths are neither full format and must not certify provenance.
    public static Regex CommitHash { get; } = CommitHashPattern();

    [GeneratedRegex(@"\A(?:[a-f0-9]{40}|[a-f0-9]{64})\z")]
    private static partial Regex CommitHashPattern();

    /// <summary>
    /// The variables that point git at a repository. A hook or wrapper that runs the process sets them, and they would override
    /// <c>cwd</c>, so <see cref="RunAsync"/> removes them (.NET-only; upstream passes the parent's environment through, as
    /// <see cref="RunGitAsync"/> does).
    /// </summary>
    public static IReadOnlyList<string> RepositoryLocationVariables { get; } =
    [
        "GIT_DIR",
        "GIT_WORK_TREE",
        "GIT_COMMON_DIR",
        "GIT_INDEX_FILE",
        "GIT_OBJECT_DIRECTORY",
        "GIT_ALTERNATE_OBJECT_DIRECTORIES",
        "GIT_PREFIX",
    ];

    /// <summary>
    /// One git command's trimmed stdout; null when git is missing, slow, or refuses. A cancelled <paramref name="cancellationToken"/>
    /// still surfaces as a cancellation. <paramref name="budget"/> replaces the one-second budget (.NET-only, for tests).
    /// </summary>
    public static async Task<string?> RunAsync(
        string cwd,
        IReadOnlyList<string> args,
        CancellationToken cancellationToken = default,
        TimeSpan? budget = null
    )
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        foreach (var inherited in RepositoryLocationVariables)
        {
            info.Environment.Remove(inherited);
        }

        // Git never waits for the parent's terminal.
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        // CancelAfter fires on the thread pool, so a budget of zero could still lose the race to a git that answers at once.
        var allowed = budget ?? Budget;
        if (allowed == TimeSpan.Zero)
        {
            timeout.Cancel();
        }
        else
        {
            timeout.CancelAfter(allowed);
        }

        Process? process = null;
        try
        {
            timeout.Token.ThrowIfCancellationRequested();
            process = Process.Start(info);
            if (process is null)
            {
                return null;
            }

            process.StandardInput.Close();

            // Both streams are read while the process runs, so a full pipe cannot hold it.
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var text = await stdout.ConfigureAwait(false);
            await stderr.ConfigureAwait(false);
            return process.ExitCode == 0 ? text.Trim() : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
        finally
        {
            if (process is not null)
            {
                KillTree(process);
                process.Dispose();
            }
        }
    }

    /// <summary>
    /// Runs git once in <paramref name="cwd"/>: its exit code and output, whatever the code (upstream's <c>runGit</c>). Git that is
    /// missing or prints past <paramref name="maxBuffer"/> characters of either stream is a <see cref="GitFailure"/>; a cancelled token
    /// surfaces as a cancellation, and the caller reads its own token for why.
    /// </summary>
    public static async Task<GitResult> RunGitAsync(
        string cwd,
        IReadOnlyList<string> args,
        CancellationToken cancellationToken = default,
        int maxBuffer = 1024 * 1024,
        IReadOnlyDictionary<string, string?>? environment = null
    )
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var (key, value) in environment ?? new Dictionary<string, string?>())
        {
            // A null value unsets the variable, as upstream's undefined does.
            if (value is null)
            {
                info.Environment.Remove(key);
            }
            else
            {
                info.Environment[key] = value;
            }
        }

        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        var name = CommandOf(args);
        Process? process = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                process = Process.Start(info);
            }
            catch (Win32Exception)
            {
                throw new GitFailure("git was not found");
            }

            if (process is null)
            {
                throw new GitFailure("git was not found");
            }

            process.StandardInput.Close();

            // Both streams are read while the process runs, so a full pipe cannot hold it.
            var stdout = ReadBoundedAsync(process.StandardOutput, maxBuffer, cancellationToken);
            var stderr = ReadBoundedAsync(process.StandardError, maxBuffer, cancellationToken);
            // A reader the wait outlives is never left with an unobserved fault.
            _ = stdout.ContinueWith(
                finished => finished.Exception,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously
            );
            _ = stderr.ContinueWith(
                finished => finished.Exception,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously
            );
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var text = await stdout.ConfigureAwait(false);
            var errors = await stderr.ConfigureAwait(false);
            if (text is null || errors is null)
            {
                throw new GitFailure($"git {name} printed more than {maxBuffer / 1024 / 1024} MiB");
            }

            return new GitResult(process.ExitCode, text, errors);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            throw new GitFailure($"git {name}: {error.Message}");
        }
        finally
        {
            if (process is not null)
            {
                KillTree(process);
                process.Dispose();
            }
        }
    }

    /// <summary>How much one git call that lists files may print: a diff's file list on a large monorepo runs to megabytes (upstream's <c>GIT_MAX_BUFFER</c>, in characters).</summary>
    public const int GitMaxBuffer = 256 * 1024 * 1024;

    /// <summary>The git command <paramref name="args"/> run, as a failure names it: the first that is no option of git itself, such as <c>--literal-pathspecs</c>.</summary>
    private static string CommandOf(IReadOnlyList<string> args) =>
        args.FirstOrDefault(arg => !arg.StartsWith('-')) ?? "";

    /// <summary>A git call's stdout, under <paramref name="environment"/> when set; a non-zero exit is a <see cref="GitFailure"/> quoting what git said (upstream's <c>gitOutput</c>).</summary>
    public static async Task<string> GitOutputAsync(
        string cwd,
        IReadOnlyList<string> args,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string?>? environment = null
    )
    {
        var result = await RunGitAsync(cwd, args, cancellationToken, GitMaxBuffer, environment).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.Stdout : throw new GitFailure(FailureText(args, result));
    }

    /// <summary>
    /// <c>git rev-parse: not a git repository</c>: the command and what git said went wrong, without its <c>fatal:</c> prefix and cut to
    /// 200 code points. That is the first line git marked <c>fatal:</c> or <c>error:</c>, since a warning may come before it, else the first
    /// line it wrote (upstream's <c>gitFailureText</c>).
    /// </summary>
    public static string FailureText(IReadOnlyList<string> args, GitResult result)
    {
        var lines = result.Stderr.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        var said = lines.Find(line =>
            line.StartsWith("fatal: ", StringComparison.Ordinal) || line.StartsWith("error: ", StringComparison.Ordinal)
        )
            ?? lines.FirstOrDefault()
            ?? $"exited with code {result.ExitCode}";
        foreach (var prefix in new[] { "fatal: ", "error: " })
        {
            if (said.StartsWith(prefix, StringComparison.Ordinal))
            {
                said = said[prefix.Length..];
                break;
            }
        }

        return $"git {CommandOf(args)}: {ReportFormat.Ellipsize(said, 200)}";
    }

    /// <summary>The repository <paramref name="cwd"/> is in, by its absolute root (upstream's <c>repositoryRoot</c>).</summary>
    public static async Task<string> RepositoryRootAsync(string cwd, CancellationToken cancellationToken)
    {
        var root = await RootBesideGitDirAsync(cwd, cancellationToken).ConfigureAwait(false)
            ?? WithoutNewline(
                await GitOutputAsync(cwd, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false)
            );
        return root.Length == 0
            ? throw new GitFailure("git rev-parse --show-toplevel printed no repository root")
            : root;
    }

    /// <summary>
    /// The top of the worktree around <paramref name="cwd"/> when an absolute <c>GIT_DIR</c> alone names the repository git finds there, as
    /// git sets it for a hook of a linked worktree; git would then take <paramref name="cwd"/> for the top. Null otherwise (upstream's
    /// <c>rootBesideGitDir</c>).
    /// </summary>
    private static async Task<string?> RootBesideGitDirAsync(string cwd, CancellationToken cancellationToken)
    {
        var gitDir = Environment.GetEnvironmentVariable("GIT_DIR");
        if (
            gitDir is null
            || Environment.GetEnvironmentVariable("GIT_WORK_TREE") is not null
            || !Path.IsPathFullyQualified(gitDir)
        )
        {
            return null;
        }

        var named = RunGitAsync(cwd, ["rev-parse", "--absolute-git-dir"], cancellationToken);
        var discovered = RunGitAsync(
            cwd,
            ["rev-parse", "--absolute-git-dir", "--show-toplevel"],
            cancellationToken,
            environment: new Dictionary<string, string?> { ["GIT_DIR"] = null }
        );
        await Task.WhenAll(named, discovered).ConfigureAwait(false);
        var (own, found) = (await named.ConfigureAwait(false), await discovered.ConfigureAwait(false));
        return
            own.ExitCode != 0 || found.ExitCode != 0 || !found.Stdout.StartsWith(own.Stdout, StringComparison.Ordinal)
            ? null
            : WithoutNewline(found.Stdout[own.Stdout.Length..]);
    }

    /// <summary><paramref name="output"/> without its last line break (upstream's <c>withoutNewline</c>).</summary>
    private static string WithoutNewline(string output) =>
        output.EndsWith("\r\n", StringComparison.Ordinal) ? output[..^2]
        : output.EndsWith('\n') ? output[..^1]
        : output;

    /// <summary>
    /// Runs <paramref name="work"/>, every git call of which takes its token, within <paramref name="budget"/> and the caller's
    /// <paramref name="interrupt"/> (upstream's <c>withGitBudget</c>). A cancel of <paramref name="interrupt"/> surfaces as a cancellation,
    /// where upstream rejects with <c>INTERRUPTED</c>. Otherwise an <see cref="E2EException"/> stands, and anything else is
    /// <paramref name="failure"/> given the reason, which is the budget once it ran out.
    /// </summary>
    public static async Task<T> WithGitBudgetAsync<T>(
        CancellationToken interrupt,
        TimeSpan budget,
        Func<CancellationToken, Task<T>> work,
        Func<string, Exception, Exception> failure
    )
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(interrupt);
        if (budget == TimeSpan.Zero)
        {
            deadline.Cancel();
        }
        else
        {
            deadline.CancelAfter(budget);
        }

        try
        {
            interrupt.ThrowIfCancellationRequested();
            return await work(deadline.Token).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not E2EException)
        {
            interrupt.ThrowIfCancellationRequested();
            var why =
                cause is OperationCanceledException
                    ? "git did not answer within " + Time.BudgetText((long)budget.TotalMilliseconds)
                : cause is GitFailure ? cause.Message
                : cause.ToString();
            throw failure(why, cause);
        }
    }

    /// <summary>The text of <paramref name="reader"/>, or null once it passes <paramref name="maxChars"/> characters. The rest is still drained, so git is never held on a full pipe.</summary>
    private static async Task<string?> ReadBoundedAsync(
        StreamReader reader,
        int maxChars,
        CancellationToken cancellationToken
    )
    {
        var text = new System.Text.StringBuilder();
        var buffer = new char[8192];
        var over = false;
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (!over)
            {
                text.Append(buffer, 0, read);
                over = text.Length > maxChars;
            }
        }

        return over ? null : text.ToString();
    }

    private static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            // It ended on its own between the check and the kill.
        }
    }
}

/// <summary>One git call's exit code and output (upstream's <c>GitResult</c>).</summary>
internal sealed record GitResult(int ExitCode, string Stdout, string Stderr);

/// <summary>Git could not answer: it is missing, printed too much, or failed outright. The message says which (upstream's <c>GitFailure</c>).</summary>
internal sealed class GitFailure(string message) : Exception(message);
