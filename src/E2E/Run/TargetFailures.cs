// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// The targets that can no longer run their tests, and why: a <c>server()</c> or <c>app.command</c> exited, or a service they need reported a
/// failure (upstream's <c>TargetFailure</c>, <c>run/scheduler.ts</c>).
/// </summary>
internal sealed record TargetFailure(IReadOnlyList<string> TargetNames, E2EException Error);

/// <summary>
/// The target failures of one run (.NET-only holder: upstream's runner hands each one to its scheduler, and the port has no scheduler, so the
/// run loops and the test fixtures read them here). A target fails once; the first failure is its reason.
/// </summary>
internal sealed class TargetFailures(E2EConfig config)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, E2EException> _failed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _signals = new(StringComparer.Ordinal);
    private readonly List<Action<TargetFailure>> _observers = [];

    /// <summary>Every target of the run: a run of several targets sets all of them, since each one runs on a narrowed config.</summary>
    public IReadOnlyList<TargetConfig> Targets { get; set; } = config.Targets;

    /// <summary>Fails the targets that see or need the service (upstream's <c>dependents</c> in <c>runner.ts</c>).</summary>
    public void ServiceFailed(string service, E2EException error)
    {
        var resolved = ResolvedServices.Resolve(config.ServiceEntries);
        Report(
            new TargetFailure(
                [
                    .. Targets
                        .Where(target =>
                            ResolvedServices.ToStart(resolved, target.Needs).Any(entry => entry.Name == service)
                        )
                        .Select(target => target.Name),
                ],
                error
            )
        );
    }

    /// <summary>Records the failure for the targets that have none yet, tells the observers, then cancels those targets' signals.</summary>
    public void Report(TargetFailure failure)
    {
        string[] names;
        Action<TargetFailure>[] observers;
        lock (_gate)
        {
            names = [.. failure.TargetNames.Where(name => _failed.TryAdd(name, failure.Error))];
            observers = [.. _observers];
        }

        if (names.Length == 0)
        {
            return;
        }

        foreach (var observer in observers)
        {
            observer(failure with { TargetNames = names });
        }

        foreach (var name in names)
        {
            Source(name).Cancel();
        }
    }

    /// <summary>Observes the failures reported from now on, until the returned value is disposed.</summary>
    public IDisposable Observe(Action<TargetFailure> observer)
    {
        lock (_gate)
        {
            _observers.Add(observer);
        }

        return new Observation(this, observer);
    }

    /// <summary>Why the target failed, or null while it can run.</summary>
    public E2EException? For(string target)
    {
        lock (_gate)
        {
            return _failed.GetValueOrDefault(target);
        }
    }

    /// <summary>Cancelled once the target failed.</summary>
    public CancellationToken SignalFor(string target) => Source(target).Token;

    /// <summary>The reason the target's queued tests are skipped with: the first line of the failure, redacted (upstream's <c>appExited</c>).</summary>
    public string? SkipReasonFor(string target) =>
        For(target) is { } error ? Redact(error.Message).Split('\n')[0] : null;

    /// <summary>Throws the target's failure, redacted, for a test that would start on it.</summary>
    public void ThrowIfFailed(string target)
    {
        if (ErrorFor(target) is { } error)
        {
            throw error;
        }
    }

    /// <summary>A fresh, redacted copy of the target's failure, or null while it can run.</summary>
    public E2EException? ErrorFor(string target)
    {
        if (For(target) is not { } error)
        {
            return null;
        }

        var (category, code, _, _) = ErrorSerializer.Classify(error);
        var message = Redact(error.Message);
        return category == "configuration"
            ? new ConfigurationException(code, message)
            : new EngineException(code, message) { Mapped = true };
    }

    private string Redact(string text) => Secrecy.RedactError(Redactor.For(config.AllSecrets).Redact(text));

    // Never disposed: a source without a timer holds nothing, and a fixture may still read the token.
    private CancellationTokenSource Source(string target)
    {
        lock (_gate)
        {
            if (!_signals.TryGetValue(target, out var source))
            {
                _signals[target] = source = new CancellationTokenSource();
            }

            return source;
        }
    }

    private sealed class Observation(TargetFailures failures, Action<TargetFailure> observer) : IDisposable
    {
        public void Dispose()
        {
            lock (failures._gate)
            {
                failures._observers.Remove(observer);
            }
        }
    }
}
