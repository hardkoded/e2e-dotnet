// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;

namespace E2E;

/// <summary>
/// Upstream's <c>run/uncaught.ts</c>: takes the errors nobody caught in this process. A .NET unhandled exception ends the process unless
/// <see cref="ExceptionHandling.SetUnhandledExceptionHandler"/> takes it, and a task that faults unobserved is reported only once it is
/// collected, so it comes through <see cref="StrayRejections"/>, after the attempts it may belong to.
/// </summary>
internal static class Uncaught
{
    private static readonly Lock Gate = new();
    private static readonly List<Action<string, Exception>> Receivers = [];

    // The runtime takes one handler for the life of the process; another owner of it keeps it, and only rejections are caught then.
    private static readonly Lazy<bool> Installed = new(() =>
    {
        try
        {
            ExceptionHandling.SetUnhandledExceptionHandler(Handle);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            E2E.OutputCapture.Error.WriteLine("e2e: [warning] uncaught exceptions are not caught: " + ex.Message);
            return false;
        }
    });

    /// <summary>
    /// Sends each uncaught exception and unhandled rejection to <paramref name="receive"/> as an <c>UNCAUGHT_ERROR</c>, its message and causes
    /// redacted by <paramref name="redact"/>, until the result is disposed. Upstream's <c>catchUncaughtErrors</c>.
    /// </summary>
    public static IDisposable CatchUncaughtErrors(Action<InfrastructureException> receive, Func<string, string> redact)
    {
        ArgumentNullException.ThrowIfNull(receive);
        ArgumentNullException.ThrowIfNull(redact);
        _ = Installed.Value;
        void Report(string what, Exception cause)
        {
            var message = redact(what + " in the runner process: " + ErrorSerializer.Classify(cause).Message);
            receive(new InfrastructureException("UNCAUGHT_ERROR", message, ErrorRedaction.Cause(cause, redact)!));
        }

        var rejections = StrayRejections.OnProcess(cause => Report("unhandled rejection", cause));
        lock (Gate)
        {
            Receivers.Add(Report);
        }

        return new Release(() =>
        {
            rejections.Dispose();
            lock (Gate)
            {
                Receivers.Remove(Report);
            }
        });
    }

    private static bool Handle(Exception exception)
    {
        Action<string, Exception>[] receivers;
        lock (Gate)
        {
            receivers = [.. Receivers];
        }

        // With nobody listening, the process ends as it would have.
        foreach (var receive in receivers)
        {
            receive("uncaught exception", exception);
        }

        return receivers.Length > 0;
    }

    private sealed class Release(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}

/// <summary>
/// One run's handling of what nobody caught: the first such error cancels <see cref="Token"/>, as upstream's <c>endOnUncaught</c> aborts the
/// run (<c>run/runner.ts</c>). .NET-only type: upstream keeps these in closures of <c>run</c>, and the port's exploration has no runner.
/// </summary>
internal sealed class UncaughtRun : IDisposable
{
    private readonly CancellationTokenSource _aborted;
    private readonly IDisposable? _release;
    private readonly Lock _gate = new();
    private InfrastructureException? _error;
    private bool _disposed;

    public UncaughtRun(bool catchUncaught, Func<string, string> redact, CancellationToken cancellationToken)
    {
        _aborted = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _release = catchUncaught ? Uncaught.CatchUncaughtErrors(EndOnUncaught, redact) : null;
    }

    /// <summary>What the run runs under: the caller's cancel, or an uncaught error.</summary>
    public CancellationToken Token => _aborted.Token;

    /// <summary>The first error nobody caught; null when there is none.</summary>
    public InfrastructureException? Error => Volatile.Read(ref _error);

    /// <summary>
    /// Lets what the teardown left behind land, then stops catching and returns <see cref="Error"/>. Upstream's <c>eventLoopTurn</c> before
    /// <c>releaseUncaught</c>.
    /// </summary>
    public async Task<InfrastructureException?> ReleaseAsync()
    {
        if (_release is not null)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), CancellationToken.None).ConfigureAwait(false);
            StrayRejections.Collect();
            _release.Dispose();
        }

        return Error;
    }

    public void Dispose()
    {
        _release?.Dispose();
        lock (_gate)
        {
            _disposed = true;
            _aborted.Dispose();
        }
    }

    private void EndOnUncaught(InfrastructureException error)
    {
        if (Interlocked.CompareExchange(ref _error, error, null) is not null)
        {
            return;
        }

        // An error taken as the run ends finds the source disposed.
        lock (_gate)
        {
            if (!_disposed)
            {
                // Not Cancel: its callbacks would run on the thread that faulted.
                _ = _aborted.CancelAsync();
            }
        }
    }
}
