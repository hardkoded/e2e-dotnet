// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Reports;

namespace E2E;

/// <summary>One consumer of the run's events (upstream's <c>RunEventSubscriber</c>): a name for the diagnostic and the sink. A <see cref="Viewer"/> shows the run to the terminal.</summary>
internal sealed record RunEventSubscriber(string Name, Action<RunEvent> OnEvent)
{
    /// <summary>Whether this sink shows the run, so the runner prints no run error itself (upstream's <c>viewer</c>).</summary>
    public bool Viewer { get; init; }

    /// <summary>Whether this sink is the runner's own printer (upstream's <c>runner (printing)</c>), which takes viewers' events without showing the run.</summary>
    public bool Printing { get; init; }

    /// <summary>The claim of the run this sink belongs to, which redacts the line saying it threw. .NET-only: one process may hold several runs.</summary>
    public RunnerOutput? Output { get; init; }
}

/// <summary>
/// The single writer of a run's events (upstream's <c>createRunEventEmitter</c>, <c>run/events.ts</c>): it stamps <c>seq</c> and <c>at</c>, and hands each event to
/// every subscriber in order. Subscribers are quarantined independently, so one broken sink cannot silence another, and each quarantine is one
/// stderr line naming the sink, the event, and the error. .NET-only: it is thread-safe and takes subscribers while it runs, since sessions of
/// one test process emit from whatever thread their test runs on, where upstream's emitter is called from one thread; delivery holds one lock,
/// so every sink sees the events in <c>seq</c> order. Not ported: async sinks, since the port's sinks are synchronous.
/// </summary>
internal sealed partial class RunEventEmitter
{
    private readonly Lock _gate = new();
    private readonly List<RunEventSubscriber> _subscribers = [];
    private readonly HashSet<RunEventSubscriber> _quarantined = [];
    private readonly System.Collections.Concurrent.ConcurrentQueue<(
        RunEventFact Fact,
        ExecutionContext? Flow,
        bool Viewers
    )> _posted = new();
    private long _seq;

    /// <summary>Set while a sink handles an event, and so in any work it starts there.</summary>
    private static readonly AsyncLocal<bool> Handling = new();

    private int _scheduled;

    /// <summary>Whether this flow is inside a sink, or was started by one.</summary>
    public static bool InSink => Handling.Value;

    /// <summary>Whether this thread is inside this emitter, so what it prints now is a sink's own.</summary>
    public bool Delivering => _gate.IsHeldByCurrentThread;

    /// <summary>Whether anyone listens, so a producer can skip building a fact nobody reads.</summary>
    public bool HasSubscribers
    {
        get
        {
            lock (_gate)
            {
                return _subscribers.Count > 0;
            }
        }
    }

    /// <summary>Whether a viewer that has not been quarantined is listening (upstream's <c>showsRun</c>).</summary>
    public bool ShowsRun
    {
        get
        {
            lock (_gate)
            {
                return _subscribers.Any(subscriber => subscriber.Viewer && !_quarantined.Contains(subscriber));
            }
        }
    }

    /// <summary>Adds a sink that sees the events emitted from now on. Disposing the result removes it.</summary>
    public IDisposable Subscribe(RunEventSubscriber subscriber)
    {
        ArgumentNullException.ThrowIfNull(subscriber);
        var nested = _gate.IsHeldByCurrentThread;
        lock (_gate)
        {
            // What was posted before it listened is not its own. A sink that subscribes is inside a delivery already.
            if (!nested)
            {
                DeliverPosted();
            }

            _subscribers.Add(subscriber);
        }

        return new Subscription(this, subscriber);
    }

    /// <summary>Stamps a fact with the next place in the order for one sink that takes it directly; no subscriber sees it.</summary>
    public RunEvent Stamp(RunEventFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        lock (_gate)
        {
            return new RunEvent(++_seq, DateTimeOffset.UtcNow, fact);
        }
    }

    /// <summary>Stamps the fact and hands it to every sink that has not been quarantined, after the facts posted before it.</summary>
    public void Emit(RunEventFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        lock (_gate)
        {
            DeliverPosted();
            Deliver(fact);
        }
    }

    /// <summary>
    /// <see cref="Emit"/> that only queues: the fact is delivered on a pool thread, or by the next to emit or unsubscribe, in the order posted.
    /// .NET-only: a write to <see cref="Console.Out"/> holds the writer's lock, under which no sink may run, since a sink may wait for a thread
    /// that is printing. The sinks see the poster's flow.
    /// </summary>
    public void Post(RunEventFact fact, bool viewers = false)
    {
        ArgumentNullException.ThrowIfNull(fact);
        _posted.Enqueue((fact, ExecutionContext.Capture(), viewers));
        if (Interlocked.Exchange(ref _scheduled, 1) == 0)
        {
            ThreadPool.UnsafeQueueUserWorkItem(static emitter => emitter.Drain(), this, preferLocal: false);
        }
    }

    private void Drain()
    {
        Volatile.Write(ref _scheduled, 0);
        lock (_gate)
        {
            DeliverPosted();
        }
    }

    /// <summary>Delivers what was posted so far (.NET-only: upstream's emitter is called on the thread that writes).</summary>
    public void Flush()
    {
        lock (_gate)
        {
            DeliverPosted();
        }
    }

    private void DeliverPosted()
    {
        while (_posted.TryDequeue(out var posted))
        {
            if (posted.Flow is null)
            {
                Deliver(posted.Fact, posted.Viewers);
            }
            else
            {
                ExecutionContext.Run(posted.Flow, _ => Deliver(posted.Fact, posted.Viewers), null);
            }
        }
    }

    // `viewers` is upstream's `'viewers'` audience.
    private void Deliver(RunEventFact fact, bool viewers = false)
    {
        if (_subscribers.Count == 0)
        {
            return;
        }

        var runEvent = new RunEvent(++_seq, DateTimeOffset.UtcNow, fact);
        // The runner's printers come last, as upstream lists `runner (printing)`: a viewer that throws on this event is quarantined before they
        // ask whether one shows the run.
        foreach (var subscriber in _subscribers.OrderBy(each => each.Printing).ToArray())
        {
            if (_quarantined.Contains(subscriber) || (viewers && !subscriber.Viewer && !subscriber.Printing))
            {
                continue;
            }

            var handling = Handling.Value;
            try
            {
                Handling.Value = true;
                subscriber.OnEvent(runEvent);
            }
            catch (Exception cause)
            {
                // Several events may fail at one sink; the first names it, the rest find it quarantined.
                _quarantined.Add(subscriber);
                Write(
                    subscriber.Output ?? RunnerOutput.Process,
                    $"e2e: reporter \"{subscriber.Name}\" threw on {EventType(fact)}: {cause.Message}; ignoring it for the rest of the run"
                );
            }
            finally
            {
                Handling.Value = handling;
            }
        }
    }

    // Upstream writes the warning through `processOutput.captured`: while a run claims the output it is redacted and told as an `output` event.
    private static void Write(RunnerOutput? output, string line)
    {
        if (output is null)
        {
            E2E.OutputCapture.Error.WriteLine(line);
            return;
        }

        using (output.PassingAs(OutputPassing.Captured))
        {
            Console.Error.WriteLine(line);
        }
    }

    // The fact as upstream's `type` names it: `SetupEvent` is `setup`, `RunStartedEvent` is `run-started`, `StepProgressEvent` is `step`.
    private static string EventType(RunEventFact fact)
    {
        if (fact is StepProgressEvent)
        {
            return "step";
        }

        var name = fact.GetType().Name;
        return TypeWords()
            .Replace(name.EndsWith("Event", StringComparison.Ordinal) ? name[..^"Event".Length] : name, "$1-$2")
            .ToLowerInvariant();
    }

    [GeneratedRegex("([a-z])([A-Z])")]
    private static partial Regex TypeWords();

    private sealed class Subscription(RunEventEmitter owner, RunEventSubscriber subscriber) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._gate)
            {
                // What was posted while it listened is still its own.
                owner.DeliverPosted();
                owner._subscribers.Remove(subscriber);
                owner._quarantined.Remove(subscriber);
            }
        }
    }
}

/// <summary>
/// The process's run events. .NET-only: upstream's runner owns one emitter for the run it starts; a .NET test run has no such owner, so the
/// sessions and the run fixtures of one process write to this bus, and the reporters of the run subscribe to it (see <see cref="Reporters"/>).
/// <see cref="CreateRunEventEmitter"/> is upstream's own function, for a writer with sinks of its own.
/// </summary>
internal static class RunEvents
{
    private static readonly RunEventEmitter Bus = new();

    /// <summary>Whether a sink listens to the process's events.</summary>
    public static bool HasSubscribers => Bus.HasSubscribers;

    /// <summary>Whether a sink that shows the run is listening.</summary>
    public static bool ShowsRun => Bus.ShowsRun;

    /// <summary>Writes a fact to the process's events. A fact nobody listens to costs nothing; a sink that throws is quarantined.</summary>
    public static void Emit(RunEventFact fact) => Bus.Emit(fact);

    /// <summary>Writes a fact without waiting for a delivery in flight on another thread (<see cref="RunEventEmitter.Post"/>).</summary>
    public static void Post(RunEventFact fact, bool viewers = false) => Bus.Post(fact, viewers);

    /// <summary>Delivers what was posted so far (<see cref="RunEventEmitter.Flush"/>).</summary>
    public static void Flush() => Bus.Flush();

    /// <summary>Whether this thread is delivering an event of the process's.</summary>
    public static bool Delivering => Bus.Delivering;

    /// <summary>Stamps a fact with the process's next place in the order, without handing it to any sink (.NET-only).</summary>
    public static RunEvent Stamp(RunEventFact fact) => Bus.Stamp(fact);

    /// <summary>Adds a sink to the process's events; disposing the result removes it.</summary>
    public static IDisposable Subscribe(RunEventSubscriber subscriber) => Bus.Subscribe(subscriber);

    /// <summary>
    /// Builds a run's event writer over <paramref name="subscribers"/>. Returns a no-op when there is no subscriber, so call sites never branch.
    /// </summary>
    public static Action<RunEventFact> CreateRunEventEmitter(IEnumerable<RunEventSubscriber?> subscribers)
    {
        var active = subscribers.OfType<RunEventSubscriber>().ToList();
        if (active.Count == 0)
        {
            return _ => { };
        }

        var emitter = new RunEventEmitter();
        foreach (var subscriber in active)
        {
            emitter.Subscribe(subscriber);
        }

        return emitter.Emit;
    }
}
