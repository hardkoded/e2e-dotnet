// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>A host's output directory, and what removes it when the host made it. Upstream's <c>HostOutput</c> (<c>run/host-lifecycle.ts</c>).</summary>
internal sealed class HostOutput
{
    private readonly bool _owned;

    internal HostOutput(string dir, bool owned)
    {
        Dir = dir;
        _owned = owned;
    }

    public string Dir { get; }

    /// <summary>Removes the directory when it is a temporary one; never throws. Upstream's <c>remove</c>.</summary>
    public Task RemoveAsync()
    {
        if (_owned)
        {
            try
            {
                Directory.Delete(Dir, recursive: true);
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // A directory that is gone, or that a process still holds, is no reason to fail a close.
                return Task.CompletedTask;
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>What the session of a context a test made hands the test as it closes. Upstream's <c>ClosingHandoff</c> (<c>run/host-lifecycle.ts</c>).</summary>
internal interface IClosingHandoff
{
    /// <summary>Waits for the screenshots, recordings, and downloads still being handed on.</summary>
    Task SettleScreenshotsAsync();

    /// <summary>Hands on the videos the session recorded.</summary>
    Task VideosAsync(IReadOnlyList<SessionVideo> recordings);
}

/// <summary>
/// The output directory and the end of a host with a session on it, as a <c>launch()</c> worker (<c>core/launch.ts</c>) and a context
/// <c>context.create()</c> makes share them, so the order of the cleanup lives once. Upstream's <c>run/host-lifecycle.ts</c>.
/// </summary>
internal static class HostLifecycle
{
    /// <summary>
    /// Runs <paramref name="open"/> with the host's output directory: <paramref name="given"/>, else a fresh temporary one named after
    /// <paramref name="prefix"/>, which is removed when <paramref name="open"/> fails. Upstream's <c>openWithOutput</c>.
    /// </summary>
    public static async Task<(TOpened Opened, HostOutput Output)> OpenWithOutputAsync<TOpened>(
        string? given,
        string prefix,
        Func<HostOutput, Task<TOpened>> open
    )
    {
        ArgumentNullException.ThrowIfNull(open);
        var output = new HostOutput(given ?? Directory.CreateTempSubdirectory(prefix).FullName, given is null);
        try
        {
            return (await open(output).ConfigureAwait(false), output);
        }
        catch
        {
            // The opening's failure is what the caller meets, not a cleanup's after it.
            await output.RemoveAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Ends a <c>launch()</c> context's session: the attempt first, which cancels the calls still running on it, then
    /// <paramref name="closers"/> in order (the cache settlement, whose snapshot the caller took before this call). Returns what it
    /// found. Upstream's <c>closeSession</c>, whose caller cancels the attempt before the closers run.
    /// </summary>
    public static async Task<List<Exception>> CloseSessionAsync(
        StandaloneAttempt attempt,
        IReadOnlyList<Func<Task>> closers
    )
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(closers);
        var errors = new List<Exception>();
        try
        {
            errors.AddRange(await attempt.CloseAsync().ConfigureAwait(false));
        }
#pragma warning disable CA1031 // The attempt's own close failing is reported with what the closers found.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(cause);
        }

        foreach (var closer in closers)
        {
            try
            {
                await closer().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Whatever a closer throws, a cancellation included, is reported after the attempt is closed.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                errors.Add(cause);
            }
        }

        return errors;
    }

    /// <summary>
    /// Ends the session of a context a test made: its attempt, then the screenshots and the videos it hands the test, which must hold
    /// its copies before the host removes the originals. Returns what it found. Upstream's <c>closeGuestSession</c>.
    /// </summary>
    public static async Task<List<Exception>> CloseGuestSessionAsync(StandaloneAttempt attempt, IClosingHandoff guest)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(guest);
        var errors = new List<Exception>();
        try
        {
            errors.AddRange(await attempt.CloseAsync().ConfigureAwait(false));
        }
#pragma warning disable CA1031 // The attempt's own close failing is reported with what the handoffs found; they still run.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(cause);
        }

        try
        {
            await guest.SettleScreenshotsAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A failed handoff is a cleanup failure, and the videos are still owed.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(cause);
        }

        try
        {
            await guest.VideosAsync(attempt.Videos()).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A failed handoff is a cleanup failure.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(cause);
        }

        return errors;
    }

    /// <summary>
    /// Ends a host: its open session first, then the engine, then its output directory. Returns what it found, in that order. Upstream's <c>closeHost</c>.
    /// </summary>
    public static async Task<List<Exception>> CloseHostAsync(
        Func<Task<IReadOnlyList<Exception>>> session,
        StandaloneHost host,
        HostOutput output
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(output);
        var errors = new List<Exception>(await session().ConfigureAwait(false));
        try
        {
            errors.AddRange(await host.CloseAsync().ConfigureAwait(false));
        }
        finally
        {
            await output.RemoveAsync().ConfigureAwait(false);
        }

        return errors;
    }

    /// <summary>
    /// Throws what closing found as one <see cref="AggregateException"/>, <paramref name="what"/> naming the close and <paramref name="prefix"/>
    /// going before each failure; nothing when it found nothing. Upstream's <c>throwClosingErrors</c>.
    /// </summary>
    public static void ThrowClosingErrors(IReadOnlyList<Exception> errors, string what, string prefix = "")
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            return;
        }

        var thrown =
            prefix.Length == 0
                ? errors
                : errors
                    .Select(
                        Exception (error) =>
                            new EngineException(
                                error is E2EException coded ? coded.Code : EngineErrorCodes.EngineFailure,
                                prefix + error.Message,
                                error
                            )
                    )
                    .ToList();
        throw new AggregateException(
            $"{what} failed: {string.Join("; ", thrown.Select(error => error.Message))}",
            thrown
        );
    }
}
